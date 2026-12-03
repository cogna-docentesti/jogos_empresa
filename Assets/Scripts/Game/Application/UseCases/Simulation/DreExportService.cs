// Game/Application/UseCases/Simulation/DreExportService.cs
// Caso de uso "exportar a DRE": junta os meses fechados da sessão (relatórios do motor, gravados
// no fechamento do dia 30) num demonstrativo e pede aos adaptadores o arquivo.
//
// O demonstrativo traz, por mês e no total do trimestre:
//   DRE por competência, fluxo de caixa, balanço no fim de cada mês, indicadores e políticas escolhidas.
// Despesas saem com sinal negativo, para a soma das linhas bater com o lucro líquido.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Game.Application.Ports.Out;
using Game.Domain.Simulation;

namespace Game.Application.UseCases.Simulation
{
    public enum DreFormat { Money, Percent, Number, Decimal, Text }
    public enum DreRowKind { Line, Subtotal, Result }

    public sealed class DreRow
    {
        public string Label;
        public DreFormat Format = DreFormat.Money;
        public DreRowKind Kind = DreRowKind.Line;
        public double?[] Months;            // um valor por mês exportado (null = não se aplica)
        public double? Total;               // coluna da direita (soma, média ou último mês, conforme a seção)
        public string[] MonthTexts;         // usado quando Format == Text
        public string TotalText;
    }

    public sealed class DreSection
    {
        public string Title;
        public string TotalHeader;          // "Total do período", "Fim do período"...
        public List<DreRow> Rows = new List<DreRow>();
    }

    public sealed class DreExportHeader
    {
        public string SessionId, Company, Student, StudentRa;
        public DateTime GeneratedAt;
    }

    public sealed class DreStatement
    {
        public DreExportHeader Header;
        public int[] Months;                 // meses exportados, em ordem
        public List<DreSection> Sections = new List<DreSection>();
        public double NetIncomeCheck;        // diferença entre a soma das linhas e o lucro do motor (tem que dar 0)
    }

    public sealed class DreExportResult
    {
        public bool Ok;
        public string Path, Message;
        public static DreExportResult Fail(string message) => new DreExportResult { Ok = false, Message = message };
    }

    public static class DreStatementBuilder
    {
        private static double Line(MonthReport r, string name) => r.Dre.FirstOrDefault(l => l.Name == name)?.Value ?? 0;
        private static double Line(MonthReport r, DreLine line) => Line(r, line.ToString());
        private static double Cash(MonthReport r, CashLine line) => r.CashFlow.FirstOrDefault(l => l.Name == line.ToString())?.Value ?? 0;
        private static double Balance(MonthReport r, string name) => r.Balance.FirstOrDefault(l => l.Name == name)?.Value ?? 0;
        // Arredonda em centavos e tira o "-0,00" que aparece ao negar uma despesa zerada.
        private static double Cents(double value) { double v = Math.Round(value, 2); return v == 0 ? 0 : v; }

        public static DreStatement Build(IReadOnlyList<MonthReport> reports, DreExportHeader header,
            IReadOnlyDictionary<string, List<PolicyOption>> policyCatalog = null)
        {
            if (reports == null || reports.Count == 0) throw new InvalidOperationException("Nenhum mês fechado para exportar.");
            var months = reports.Where(r => r != null).OrderBy(r => r.Month).ToList();
            var statement = new DreStatement { Header = header, Months = months.Select(r => r.Month).ToArray() };

            DreRow Flow(string label, Func<MonthReport, double> get, DreRowKind kind = DreRowKind.Line)
            {
                var values = months.Select(r => (double?)Cents(get(r))).ToArray();
                return new DreRow { Label = label, Kind = kind, Months = values, Total = Cents(values.Sum(v => v ?? 0)) };
            }

            // ------------------------------------------------ DRE (competência)
            var dre = new DreSection { Title = "DRE por competência (R$)", TotalHeader = "Total do período" };
            double NetRevenue(MonthReport r) => Line(r, DreLine.GrossRevenue) - Line(r, DreLine.Taxes);
            double GrossProfit(MonthReport r) => NetRevenue(r) - Line(r, DreLine.Cmv);
            double Ebitda(MonthReport r) => GrossProfit(r) - Line(r, DreLine.Payroll) - Line(r, DreLine.Rent) - Line(r, DreLine.Marketing)
                - Line(r, DreLine.Utilities) - Line(r, DreLine.MaintenanceAndLosses) - Line(r, DreLine.OtherExpenses) + Line(r, DreLine.OtherIncome);
            double Ebit(MonthReport r) => Ebitda(r) - Line(r, DreLine.Depreciation);
            double Net(MonthReport r) => Ebit(r) - Line(r, DreLine.Interest);
            dre.Rows.Add(Flow("Receita bruta de vendas", r => Line(r, DreLine.GrossRevenue)));
            dre.Rows.Add(Flow("(-) Impostos sobre vendas", r => -Line(r, DreLine.Taxes)));
            dre.Rows.Add(Flow("(=) Receita líquida", NetRevenue, DreRowKind.Subtotal));
            dre.Rows.Add(Flow("(-) Custo das mercadorias vendidas (CMV)", r => -Line(r, DreLine.Cmv)));
            dre.Rows.Add(Flow("(=) Lucro bruto", GrossProfit, DreRowKind.Subtotal));
            dre.Rows.Add(Flow("(-) Folha de pagamento e encargos", r => -Line(r, DreLine.Payroll)));
            dre.Rows.Add(Flow("(-) Aluguel", r => -Line(r, DreLine.Rent)));
            dre.Rows.Add(Flow("(-) Marketing e fidelização", r => -Line(r, DreLine.Marketing)));
            dre.Rows.Add(Flow("(-) Contas de consumo e taxas", r => -Line(r, DreLine.Utilities)));
            dre.Rows.Add(Flow("(-) Manutenção e perdas", r => -Line(r, DreLine.MaintenanceAndLosses)));
            dre.Rows.Add(Flow("(-) Outras despesas", r => -Line(r, DreLine.OtherExpenses)));
            dre.Rows.Add(Flow("(+) Outras receitas", r => Line(r, DreLine.OtherIncome)));
            dre.Rows.Add(Flow("(=) Resultado antes de depreciação e juros (EBITDA)", Ebitda, DreRowKind.Subtotal));
            dre.Rows.Add(Flow("(-) Depreciação", r => -Line(r, DreLine.Depreciation)));
            dre.Rows.Add(Flow("(=) Resultado operacional (EBIT)", Ebit, DreRowKind.Subtotal));
            dre.Rows.Add(Flow("(-) Juros (empréstimo e cheque especial)", r => -Line(r, DreLine.Interest)));
            dre.Rows.Add(Flow("(=) Lucro líquido", Net, DreRowKind.Result));
            dre.Rows.Add(new DreRow
            {
                Label = "Margem líquida", Format = DreFormat.Percent,
                Months = months.Select(r => Line(r, DreLine.GrossRevenue) > 0 ? (double?)(Net(r) / Line(r, DreLine.GrossRevenue)) : null).ToArray(),
                Total = months.Sum(r => Line(r, DreLine.GrossRevenue)) > 0 ? months.Sum(Net) / months.Sum(r => Line(r, DreLine.GrossRevenue)) : (double?)null
            });
            statement.NetIncomeCheck = months.Sum(r => Net(r) - r.NetIncome);
            statement.Sections.Add(dre);

            // ------------------------------------------------ fluxo de caixa
            var cash = new DreSection { Title = "Fluxo de caixa (R$, pelo dia do pagamento)", TotalHeader = "Total do período" };
            cash.Rows.Add(Flow("Recebimento de vendas", r => Cash(r, CashLine.Sales)));
            cash.Rows.Add(Flow("Outras entradas", r => Cash(r, CashLine.OtherInflows)));
            cash.Rows.Add(Flow("Fornecedores", r => Cash(r, CashLine.Suppliers)));
            cash.Rows.Add(Flow("Salários", r => Cash(r, CashLine.Salaries)));
            cash.Rows.Add(Flow("Aluguel", r => Cash(r, CashLine.Rent)));
            cash.Rows.Add(Flow("Contas de consumo", r => Cash(r, CashLine.Bills)));
            cash.Rows.Add(Flow("Impostos", r => Cash(r, CashLine.Taxes)));
            cash.Rows.Add(Flow("Marketing, fidelização e treinamento", r => Cash(r, CashLine.Marketing)));
            cash.Rows.Add(Flow("Manutenção", r => Cash(r, CashLine.Maintenance)));
            cash.Rows.Add(Flow("Reações a eventos", r => Cash(r, CashLine.Events)));
            cash.Rows.Add(Flow("Juros pagos", r => Cash(r, CashLine.Interest)));
            cash.Rows.Add(Flow("Amortização do empréstimo", r => Cash(r, CashLine.Amortization)));
            cash.Rows.Add(Flow("(=) Resultado de caixa do mês", r => r.CashResult, DreRowKind.Result));
            statement.Sections.Add(cash);

            // ------------------------------------------------ balanço
            var balance = new DreSection { Title = "Balanço patrimonial no fim do mês (R$)", TotalHeader = "Fim do período" };
            DreRow Stock(string label, Func<MonthReport, double> get, DreRowKind kind = DreRowKind.Line)
            {
                var values = months.Select(r => (double?)Cents(get(r))).ToArray();
                return new DreRow { Label = label, Kind = kind, Months = values, Total = values.Last() };
            }
            double Assets(MonthReport r) => Balance(r, "Caixa") + Balance(r, "Estoque") + Balance(r, "Equipamentos líquidos");
            double Liabilities(MonthReport r) => Balance(r, "Cheque especial") + Balance(r, "Fornecedores") + Balance(r, "Contas a pagar") + Balance(r, "Empréstimos");
            double Equity(MonthReport r) => Balance(r, "Capital") + Balance(r, "Lucros acumulados");
            balance.Rows.Add(Stock("Caixa", r => Balance(r, "Caixa")));
            balance.Rows.Add(Stock("Estoque", r => Balance(r, "Estoque")));
            balance.Rows.Add(Stock("Equipamentos (valor líquido)", r => Balance(r, "Equipamentos líquidos")));
            balance.Rows.Add(Stock("(=) Ativo total", Assets, DreRowKind.Subtotal));
            balance.Rows.Add(Stock("Cheque especial", r => Balance(r, "Cheque especial")));
            balance.Rows.Add(Stock("Fornecedores a pagar", r => Balance(r, "Fornecedores")));
            balance.Rows.Add(Stock("Impostos e contas a pagar", r => Balance(r, "Contas a pagar")));
            balance.Rows.Add(Stock("Empréstimos", r => Balance(r, "Empréstimos")));
            balance.Rows.Add(Stock("(=) Passivo total", Liabilities, DreRowKind.Subtotal));
            balance.Rows.Add(Stock("Capital social", r => Balance(r, "Capital")));
            balance.Rows.Add(Stock("Lucros (prejuízos) acumulados", r => Balance(r, "Lucros acumulados")));
            balance.Rows.Add(Stock("(=) Patrimônio líquido", Equity, DreRowKind.Subtotal));
            balance.Rows.Add(Stock("(=) Passivo + patrimônio líquido", r => Liabilities(r) + Equity(r), DreRowKind.Result));
            statement.Sections.Add(balance);

            // ------------------------------------------------ indicadores
            var kpi = new DreSection { Title = "Indicadores", TotalHeader = "Período" };
            double orders = months.Sum(r => r.Orders), revenue = months.Sum(r => Line(r, DreLine.GrossRevenue));
            kpi.Rows.Add(new DreRow { Label = "Pedidos atendidos", Format = DreFormat.Number, Months = months.Select(r => (double?)Math.Round(r.Orders)).ToArray(), Total = Math.Round(orders) });
            kpi.Rows.Add(new DreRow { Label = "Ticket médio (R$)", Months = months.Select(r => (double?)Math.Round(r.AvgTicket, 2)).ToArray(), Total = orders > 0 ? Math.Round(revenue / orders, 2) : (double?)null });
            kpi.Rows.Add(new DreRow { Label = "CMV sobre a receita", Format = DreFormat.Percent, Months = months.Select(r => (double?)r.CmvRatio).ToArray(),
                Total = revenue > 0 ? months.Sum(r => Line(r, DreLine.Cmv)) / revenue : (double?)null });
            kpi.Rows.Add(new DreRow { Label = "Pedidos perdidos (da demanda)", Format = DreFormat.Percent, Months = months.Select(r => (double?)r.LostRatio).ToArray() });
            kpi.Rows.Add(new DreRow { Label = "NPS médio", Format = DreFormat.Decimal, Months = months.Select(r => (double?)Math.Round(r.NpsAverage, 1)).ToArray() });
            // O motor grava 99 quando não há contas a pagar (divisão por zero): sai em branco.
            double? Liquidity(MonthReport r) => r.CurrentLiquidity >= 99 ? (double?)null : Math.Round(r.CurrentLiquidity, 2);
            kpi.Rows.Add(new DreRow { Label = "Liquidez corrente (em branco = sem contas a pagar)", Format = DreFormat.Decimal,
                Months = months.Select(Liquidity).ToArray(), Total = Liquidity(months.Last()) });
            kpi.Rows.Add(new DreRow { Label = "Reputação no fim do mês", Format = DreFormat.Decimal, Months = months.Select(r => (double?)Math.Round(r.ReputationEnd, 1)).ToArray(), Total = Math.Round(months.Last().ReputationEnd, 1) });
            kpi.Rows.Add(new DreRow { Label = "Pontuação de gestão", Format = DreFormat.Number, Months = months.Select(r => (double?)r.Score).ToArray() });
            kpi.Rows.Add(new DreRow { Label = "Classificação", Format = DreFormat.Text, MonthTexts = months.Select(r => r.Classification ?? "").ToArray(), TotalText = months.Last().Classification ?? "" });
            statement.Sections.Add(kpi);

            // ------------------------------------------------ políticas
            var policies = new DreSection { Title = "Políticas escolhidas", TotalHeader = "" };
            foreach (var policyId in new[] { "marketing", "loyalty" })
            {
                string Label(MonthReport r)
                {
                    if (!r.HasPolicies || r.Policies == null) return "Não registrada";
                    string option = r.Policies.Get(policyId);
                    var found = policyCatalog != null && policyCatalog.TryGetValue(policyId, out var list) ? list.Find(o => o.OptionId == option) : null;
                    return found?.Label ?? option;
                }
                policies.Rows.Add(new DreRow
                {
                    Label = policyId == "marketing" ? "Marketing" : "Fidelização", Format = DreFormat.Text,
                    MonthTexts = months.Select(Label).ToArray(), TotalText = ""
                });
            }
            statement.Sections.Add(policies);
            return statement;
        }

        /// Nome de arquivo seguro para Windows e Android: DRE_<empresa>_<aaaammdd-hhmm>.<ext>
        public static string FileName(DreExportHeader header, string extension)
        {
            string company = string.IsNullOrWhiteSpace(header?.Company) ? "restaurante" : header.Company.Trim();
            var clean = new StringBuilder();
            foreach (char c in company.Normalize(NormalizationForm.FormD))
            {
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
                clean.Append(char.IsLetterOrDigit(c) && c < 128 ? c : '-');
            }
            string slug = string.Join("-", clean.ToString().Split(new[] { '-' }, StringSplitOptions.RemoveEmptyEntries));
            if (slug.Length == 0) slug = "restaurante";
            if (slug.Length > 40) slug = slug.Substring(0, 40);
            var when = header?.GeneratedAt ?? DateTime.Now;
            return $"DRE_{slug}_{when:yyyyMMdd-HHmm}.{extension}";
        }
    }

    public sealed class DreExportService
    {
        private readonly ISimulationGateway _gateway;
        private readonly IDreDocumentWriter _writer;
        private readonly IDreExportStore _store;

        public DreExportService(ISimulationGateway gateway, IDreDocumentWriter writer, IDreExportStore store)
        {
            _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
            _writer = writer ?? throw new ArgumentNullException(nameof(writer));
            _store = store ?? throw new ArgumentNullException(nameof(store));
        }

        /// Só lê o que já foi gravado no fechamento: exportar não altera a sessão.
        public DreExportResult Export(DreExportHeader header)
        {
            if (header == null || string.IsNullOrEmpty(header.SessionId)) return DreExportResult.Fail("Nenhuma sessão ativa.");
            var reports = _gateway.LoadReports(header.SessionId);
            if (reports == null || reports.Count == 0)
                return DreExportResult.Fail("Nenhum mês fechado para exportar. A DRE é gerada no fechamento do dia 30.");
            SimulationCatalog catalog = null;
            try { catalog = _gateway.LoadCatalog(); } catch (Exception) { /* sem catálogo, as políticas saem pelo id */ }
            var statement = DreStatementBuilder.Build(reports, header, catalog?.Policies);
            string path = _store.Save(DreStatementBuilder.FileName(header, _writer.Extension), _writer.Render(statement));
            return new DreExportResult { Ok = true, Path = path, Message = $"DRE de {statement.Months.Length} mês(es) exportada." };
        }
    }
}
