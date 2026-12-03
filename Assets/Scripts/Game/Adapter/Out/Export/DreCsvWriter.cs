// Game/Adapter/Out/Export/DreCsvWriter.cs
// DRE em CSV no padrão do Excel em português: separador ";", vírgula decimal e UTF-8 com BOM
// (o BOM é colocado por quem grava o arquivo). Abre com dois cliques no Excel, LibreOffice e Google Planilhas.
// Valores monetários vão sem "R$" e sem separador de milhar, para continuarem números na planilha.
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Game.Application.Ports.Out;
using Game.Application.UseCases.Simulation;

namespace Game.Adapter.Out.Export
{
    public sealed class DreCsvWriter : IDreDocumentWriter
    {
        private const char Separator = ';';
        private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

        public string Extension => "csv";

        public string Render(DreStatement s)
        {
            var sb = new StringBuilder();
            void Row(IEnumerable<string> cells) => sb.Append(string.Join(Separator.ToString(), cells.Select(Quote))).Append("\r\n");

            var h = s.Header ?? new DreExportHeader();
            Row(new[] { "Jogo de Empresas - Demonstrativos do restaurante" });
            Row(new[] { "Empresa", h.Company ?? "" });
            Row(new[] { "Participante", h.Student ?? "" });
            Row(new[] { "RA", h.StudentRa ?? "" });
            Row(new[] { "Gerado em", h.GeneratedAt.ToString("dd/MM/yyyy HH:mm", Pt) });
            Row(new[] { "Observação", "Valores em reais. Despesas e saídas com sinal negativo. DRE por competência; fluxo de caixa pelo dia do pagamento." });

            var monthHeaders = s.Months.Select(m => "Mês " + m).ToList();
            foreach (var section in s.Sections)
            {
                sb.Append("\r\n");
                var head = new List<string> { section.Title };
                head.AddRange(monthHeaders);
                if (!string.IsNullOrEmpty(section.TotalHeader)) head.Add(section.TotalHeader);
                Row(head);
                foreach (var row in section.Rows)
                {
                    var cells = new List<string> { row.Label };
                    for (int i = 0; i < s.Months.Length; i++)
                        cells.Add(row.Format == DreFormat.Text ? (row.MonthTexts != null && i < row.MonthTexts.Length ? row.MonthTexts[i] : "")
                            : Value(row.Months != null && i < row.Months.Length ? row.Months[i] : null, row.Format));
                    if (!string.IsNullOrEmpty(section.TotalHeader))
                        cells.Add(row.Format == DreFormat.Text ? row.TotalText ?? "" : Value(row.Total, row.Format));
                    Row(cells);
                }
            }
            return sb.ToString();
        }

        public static string Value(double? value, DreFormat format)
        {
            if (!value.HasValue || double.IsNaN(value.Value) || double.IsInfinity(value.Value)) return "";
            double v = value.Value;
            switch (format)
            {
                case DreFormat.Percent: return (v * 100).ToString("0.0", Pt) + "%";
                case DreFormat.Number: return v.ToString("0", Pt);
                case DreFormat.Decimal: return v.ToString("0.##", Pt);
                default: return v.ToString("0.00", Pt);
            }
        }

        public static string Quote(string cell)
        {
            cell ??= "";
            // "=", "+", "-" ou "@" no início de um TEXTO fariam o Excel tentar uma fórmula (nome digitado pelo aluno).
            bool numeric = double.TryParse(cell.TrimEnd('%'), NumberStyles.Float, Pt, out _);
            if (!numeric && cell.Length > 0 && "=+-@".IndexOf(cell[0]) >= 0) cell = "'" + cell;
            if (cell.IndexOfAny(new[] { Separator, '"', '\n', '\r' }) >= 0) return "\"" + cell.Replace("\"", "\"\"") + "\"";
            return cell;
        }
    }
}
