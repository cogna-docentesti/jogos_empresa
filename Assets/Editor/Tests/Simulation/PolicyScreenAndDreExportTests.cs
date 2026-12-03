// Assets/Editor/Tests/Simulation/PolicyScreenAndDreExportTests.cs
// Testes EditMode da tela de políticas (Marketing e Fidelização), da importação do admin
// e do export da DRE. Rodam sem cena e sem banco (SampleCatalog + gateway em memória).
using System;
using System.Collections.Generic;
using System.Linq;
using Game.Adapter.In.UI;
using Game.Adapter.Out.Export;
using Game.Application.Ports.Out;
using Game.Application.UseCases.Simulation;
using Game.Domain.Simulation;
using NUnit.Framework;

public class PolicyScreenModelTests
{
    private SimulationCatalog _cat;
    [SetUp] public void SetUp() => _cat = SampleCatalog.Build();

    [Test]
    public void So_marketing_e_fidelizacao_aparecem_para_o_aluno()
        => CollectionAssert.AreEqual(new[] { "marketing", "loyalty" }, PolicyScreenModel.PlayerFacing);

    [Test]
    public void Politicas_ocultas_voltam_ao_padrao_e_as_visiveis_ficam()
    {
        var saved = new MonthPolicies { Marketing = "high", Loyalty = "program", Supplier = "premium", Pay = "above", Training = "advanced" };
        var kept = PolicyScreenModel.KeepOnlyPlayerFacing(saved);
        var defaults = new MonthPolicies();
        Assert.AreEqual("high", kept.Marketing);
        Assert.AreEqual("program", kept.Loyalty);
        foreach (var id in MonthPolicies.PolicyIds.Except(PolicyScreenModel.PlayerFacing))
            Assert.AreEqual(defaults.Get(id), kept.Get(id), id);
        Assert.AreEqual("premium", saved.Supplier, "a entrada não pode ser alterada");
    }

    [Test]
    public void Custo_e_efeito_saem_dos_numeros_do_motor()
    {
        var low = _cat.PolicyOption("marketing", "low");
        StringAssert.Contains("1.500", PolicyScreenModel.CostText(low));
        StringAssert.Contains("por mês", PolicyScreenModel.CostText(low));
        Assert.AreEqual("Demanda até +5% · outros públicos +3%", PolicyScreenModel.EffectText(low, _cat.Constants));
        Assert.AreEqual("Sem custo", PolicyScreenModel.CostText(_cat.PolicyOption("marketing", "none")));
        Assert.AreEqual("Sem efeito na demanda", PolicyScreenModel.EffectText(_cat.PolicyOption("marketing", "none"), _cat.Constants));

        var program = _cat.PolicyOption("loyalty", "program");
        StringAssert.Contains("por pedido", PolicyScreenModel.CostText(program));
        // força 0,3 + 0,4 = 0,7; satisfação 70 -> 1 + 0,7 x 0,2 = +14%. Sem programa: +6%.
        Assert.AreEqual("Com satisfação 70: demanda +14%", PolicyScreenModel.EffectText(program, _cat.Constants));
        Assert.AreEqual("Com satisfação 70: demanda +6%", PolicyScreenModel.EffectText(_cat.PolicyOption("loyalty", "none"), _cat.Constants));
    }

    [Test]
    public void Implicacoes_do_ADM_aparecem_e_sem_texto_o_quadro_usa_custo_e_efeito()
    {
        var option = _cat.PolicyOption("marketing", "medium");
        option.Implications = new List<string> { "  Primeira  ", "", "Segunda" };
        CollectionAssert.AreEqual(new[] { "Primeira", "Segunda" }, PolicyScreenModel.Details(option, _cat.Constants));
        option.Implications = new List<string>();
        var fallback = PolicyScreenModel.Details(option, _cat.Constants);
        Assert.AreEqual(2, fallback.Count);
        StringAssert.StartsWith("Custo:", fallback[0]);
    }

    [Test]
    public void Total_soma_custos_fixos_e_por_pedido()
    {
        string text = PolicyScreenModel.TotalText(new[] { _cat.PolicyOption("marketing", "medium"), _cat.PolicyOption("loyalty", "program") });
        StringAssert.Contains("4.900", text);
        StringAssert.Contains("0,50", text);
    }
}

public class PolicyAdminSyncTests
{
    private static PolicyAdminDocument Doc() => new PolicyAdminDocument
    {
        items =
        {
            new PolicyAdminItem { id = "marketing.none", label = "Sem divulgação" },
            new PolicyAdminItem { id = "marketing.viral", label = "Campanha viral", summary = "Vídeos curtos",
                implications = { new PolicyAdminText { text = "Barata" }, new PolicyAdminText { text = " " } },
                fixedMonthlyCost = 2000, marketingMaxGain = 0.1f, marketingReach = 0.05f, marketingInvestment = 0.4f },
            new PolicyAdminItem { id = "loyalty.none", label = "Sem programa" },
            new PolicyAdminItem { id = "loyalty.program", label = "Cartão", fixedMonthlyCost = 500, costPerOrder = 0.3f, loyaltyStrength = 0.5f },
        }
    };

    private static List<PolicyOptionConfig> Asset() => new List<PolicyOptionConfig>
    {
        new PolicyOptionConfig { policyId = "marketing", optionId = "none", label = "Sem divulgação" },
        new PolicyOptionConfig { policyId = "marketing", optionId = "low", label = "Marketing baixo", fixedMonthlyCost = 1500,
            levers = new List<LeverConfig> { new LeverConfig { key = "marketing.maxGain", value = 0.05f } } },
        new PolicyOptionConfig { policyId = "loyalty", optionId = "none", label = "Sem programa" },
        new PolicyOptionConfig { policyId = "loyalty", optionId = "program", label = "Programa", fixedMonthlyCost = 900 },
        new PolicyOptionConfig { policyId = "supplier", optionId = "standard", label = "Fornecedor padrão",
            levers = new List<LeverConfig> { new LeverConfig { key = "quality", value = 0 } } },
    };

    [Test]
    public void Importa_textos_custos_e_efeitos_sem_mexer_nas_outras_politicas()
    {
        var asset = Asset();
        var log = PolicyAdminSync.Apply(asset, Doc());
        var viral = asset.Single(o => o.policyId == "marketing" && o.optionId == "viral");
        Assert.AreEqual("Vídeos curtos", viral.summary);
        CollectionAssert.AreEqual(new[] { "Barata" }, viral.implications);
        Assert.AreEqual(2000, viral.fixedMonthlyCost);
        Assert.AreEqual(0.1f, viral.levers.Single(l => l.key == "marketing.maxGain").value);
        Assert.IsFalse(asset.Any(o => o.policyId == "marketing" && o.optionId == "low"), "opção removida no admin sai do asset");
        Assert.AreEqual(0.5f, asset.Single(o => o.optionId == "program").levers.Single(l => l.key == "loyalty.strength").value);
        Assert.AreEqual(1, asset.Count(o => o.policyId == "supplier"));
        Assert.IsTrue(log.Any(l => l.Contains("marketing.viral")) && log.Any(l => l.Contains("marketing.low")));
        CollectionAssert.AreEqual(new[] { "marketing", "marketing", "loyalty", "loyalty", "supplier" }, asset.Select(o => o.policyId).ToArray());
    }

    [Test]
    public void Recusa_sem_opcao_none_id_invalido_ou_percentual_fora_da_faixa()
    {
        var doc = Doc();
        doc.items.RemoveAt(0);
        doc.items[0].marketingReach = 1.5f;
        doc.items.Add(new PolicyAdminItem { id = "Marketing Alto", label = "x" });
        var errors = PolicyAdminSync.Validate(doc);
        Assert.IsTrue(errors.Any(e => e.Contains("marketing.none")));
        Assert.IsTrue(errors.Any(e => e.Contains("marketingReach")));
        Assert.IsTrue(errors.Any(e => e.Contains("Marketing Alto")));
        Assert.Throws<InvalidOperationException>(() => PolicyAdminSync.Apply(Asset(), doc));
    }

    [Test]
    public void Exportar_e_importar_de_volta_nao_muda_nada()
    {
        var asset = Asset();
        var doc = PolicyAdminSync.FromConfig(asset, "2026-12-03T00:00:00Z");
        Assert.AreEqual(4, doc.items.Count, "só Marketing e Fidelização vão para o admin");
        Assert.AreEqual(0.05f, doc.items[1].marketingMaxGain);
        Assert.AreEqual(0, PolicyAdminSync.Apply(asset, doc).Count);
    }
}

public class DreExportTests
{
    private sealed class MemoryStore : IDreExportStore
    {
        public string FileName, Content;
        public string Save(string fileName, string content) { FileName = fileName; Content = content; return "/tmp/" + fileName; }
    }

    private static (InMemorySimulationGateway gw, string sessionId) PlayTwoMonths()
    {
        var cat = SampleCatalog.Build();
        var setup = MotorTestKit.Lanches(seed: 777);
        var gw = new InMemorySimulationGateway(cat);
        gw.CreateSession(setup);
        var svc = new SystemicMonthService(gw);
        var policies = new MonthPolicies { Marketing = "medium", Loyalty = "program" };
        for (int m = 1; m <= 2; m++)
        {
            Assert.IsTrue(svc.SavePolicies(setup.SessionId, policies).Ok);
            var sim = svc.Begin(setup.SessionId);
            while (!sim.IsFinished) { svc.Step(); while (sim.IsAwaitingDecision) MotorTestKit.PickFree(sim); }
            Assert.IsTrue(svc.Finish().result.Ok);
        }
        return (gw, setup.SessionId);
    }

    [Test]
    public void DRE_por_competencia_fecha_com_o_lucro_do_motor_e_o_balanco_fecha()
    {
        var (gw, id) = PlayTwoMonths();
        var reports = gw.LoadReports(id);
        var statement = DreStatementBuilder.Build(reports, new DreExportHeader { SessionId = id }, gw.LoadCatalog().Policies);
        CollectionAssert.AreEqual(new[] { 1, 2 }, statement.Months);
        Assert.AreEqual(0, statement.NetIncomeCheck, 0.01);

        var dre = statement.Sections[0];
        var net = dre.Rows.Single(r => r.Label == "(=) Lucro líquido");
        for (int i = 0; i < 2; i++) Assert.AreEqual(reports[i].NetIncome, net.Months[i].Value, 0.02);
        Assert.AreEqual(reports.Sum(r => r.NetIncome), net.Total.Value, 0.05);
        // as linhas simples somadas dão o lucro (sinal negativo nas despesas)
        double sum = dre.Rows.Where(r => r.Kind == DreRowKind.Line && r.Format == DreFormat.Money).Sum(r => r.Months[0].Value);
        Assert.AreEqual(reports[0].NetIncome, sum, 0.1);

        var cash = statement.Sections[1].Rows.Single(r => r.Kind == DreRowKind.Result);
        Assert.AreEqual(reports[1].CashResult, cash.Months[1].Value, 0.01);

        var balance = statement.Sections[2];
        var assets = balance.Rows.Single(r => r.Label == "(=) Ativo total");
        var sources = balance.Rows.Single(r => r.Label == "(=) Passivo + patrimônio líquido");
        Assert.AreEqual(assets.Months[1].Value, sources.Months[1].Value, 0.1);

        var marketing = statement.Sections.Last().Rows[0];
        CollectionAssert.AreEqual(new[] { "Marketing médio", "Marketing médio" }, marketing.MonthTexts);
    }

    [Test]
    public void Exporta_csv_para_excel_em_portugues_e_nao_altera_a_sessao()
    {
        var (gw, id) = PlayTwoMonths();
        var store = new MemoryStore();
        var result = new DreExportService(gw, new DreCsvWriter(), store).Export(new DreExportHeader
        {
            SessionId = id, Company = "Lanchonete São João; Ltda", Student = "=Ana", StudentRa = "123",
            GeneratedAt = new DateTime(2026, 12, 3, 16, 5, 0)
        });
        Assert.IsTrue(result.Ok, result.Message);
        Assert.AreEqual("DRE_Lanchonete-Sao-Joao-Ltda_20261203-1605.csv", store.FileName);
        var lines = store.Content.Split(new[] { "\r\n" }, StringSplitOptions.None);
        Assert.AreEqual("Empresa;\"Lanchonete São João; Ltda\"", lines[1]);
        Assert.AreEqual("Participante;'=Ana", lines[2], "texto começando com = não pode virar fórmula no Excel");
        Assert.IsTrue(lines.Any(l => l.StartsWith("DRE por competência (R$);Mês 1;Mês 2;Total do período")));
        var revenue = lines.First(l => l.StartsWith("Receita bruta de vendas;")).Split(';');
        Assert.AreEqual(4, revenue.Length);
        StringAssert.Contains(",", revenue[1]);
        Assert.IsFalse(revenue[1].Contains("R$"));
        Assert.AreEqual(2, gw.LoadReports(id).Count);
    }

    [Test]
    public void Sem_mes_fechado_avisa_e_nao_grava()
    {
        var cat = SampleCatalog.Build();
        var gw = new InMemorySimulationGateway(cat);
        var setup = MotorTestKit.Lanches(seed: 5);
        gw.CreateSession(setup);
        var store = new MemoryStore();
        var result = new DreExportService(gw, new DreCsvWriter(), store).Export(new DreExportHeader { SessionId = setup.SessionId });
        Assert.IsFalse(result.Ok);
        Assert.IsNull(store.Content);
    }

    [Test]
    public void Valores_no_formato_brasileiro()
    {
        Assert.AreEqual("-1234,50", DreCsvWriter.Value(-1234.5, DreFormat.Money));
        Assert.AreEqual("12,5%", DreCsvWriter.Value(0.125, DreFormat.Percent));
        Assert.AreEqual("", DreCsvWriter.Value(null, DreFormat.Money));
        Assert.AreEqual("-1234,50", DreCsvWriter.Quote("-1234,50"), "número negativo não ganha apóstrofo");
    }
}
