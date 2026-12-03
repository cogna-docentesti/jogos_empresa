// Assets/Editor/Simulation/PolicyAdminSync.cs
// Regras da troca de dados entre o admin (admin-data/policies.json) e o SimulationConfig.asset
// para as políticas que o aluno escolhe (Marketing e Fidelização).
//
// O pessoal de ADM preenche no portal ou na planilha (o portal converte a planilha neste JSON):
//   nome da opção, resumo, até 3 implicações, custo fixo, custo por pedido e os efeitos do motor.
// Sem UnityEditor aqui: os menus ficam no PolicyAdminImporter e os testes chamam esta classe direto.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

[Serializable] public class PolicyAdminDocument
{
    public int schemaVersion = 1;
    public string collection = "policies";
    public string updatedAt;
    public List<PolicyAdminItem> items = new List<PolicyAdminItem>();
}

[Serializable] public class PolicyAdminItem
{
    public string id;                       // "marketing.low"
    public string label, summary;
    public List<PolicyAdminText> implications = new List<PolicyAdminText>();
    public float fixedMonthlyCost, costPerOrder;
    public float marketingMaxGain, marketingReach, marketingInvestment, loyaltyStrength;   // frações (0,05 = 5%)
}

[Serializable] public class PolicyAdminText { public string text; }

public static class PolicyAdminSync
{
    public static readonly string[] Policies = { "marketing", "loyalty" };
    public const int MaxImplications = 3;
    private static readonly Regex IdPattern = new Regex("^(marketing|loyalty)\\.[a-z0-9]+(_[a-z0-9]+)*$");

    /// Campo do JSON -> chave da alavanca no motor (LeverKeys).
    public static readonly (string field, string lever)[] LeverMap =
    {
        ("marketingMaxGain", "marketing.maxGain"),
        ("marketingReach", "marketing.reach"),
        ("marketingInvestment", "marketing.investment"),
        ("loyaltyStrength", "loyalty.strength"),
    };

    private static float Read(PolicyAdminItem item, string field) => field switch
    {
        "marketingMaxGain" => item.marketingMaxGain,
        "marketingReach" => item.marketingReach,
        "marketingInvestment" => item.marketingInvestment,
        "loyaltyStrength" => item.loyaltyStrength,
        _ => 0
    };

    private static void Write(PolicyAdminItem item, string field, float value)
    {
        switch (field)
        {
            case "marketingMaxGain": item.marketingMaxGain = value; break;
            case "marketingReach": item.marketingReach = value; break;
            case "marketingInvestment": item.marketingInvestment = value; break;
            case "loyaltyStrength": item.loyaltyStrength = value; break;
        }
    }

    public static (string policy, string option) Split(string id)
    {
        int dot = id?.IndexOf('.') ?? -1;
        return dot < 0 ? (null, null) : (id.Substring(0, dot), id.Substring(dot + 1));
    }

    /// Mesmas regras do admin (shared/collections/policies.js). Lista vazia = pode importar.
    public static List<string> Validate(PolicyAdminDocument doc)
    {
        var errors = new List<string>();
        if (doc?.items == null || doc.items.Count == 0) { errors.Add("O arquivo não tem opções de política."); return errors; }
        var seen = new HashSet<string>();
        foreach (var item in doc.items)
        {
            string id = item?.id ?? "";
            if (!IdPattern.IsMatch(id)) { errors.Add($"ID inválido: \"{id}\". Use marketing.<opção> ou loyalty.<opção>."); continue; }
            if (!seen.Add(id)) errors.Add($"ID repetido: {id}.");
            if (string.IsNullOrWhiteSpace(item.label)) errors.Add($"{id}: preencha o nome da opção.");
            if ((item.implications?.Count ?? 0) > MaxImplications) errors.Add($"{id}: no máximo {MaxImplications} implicações.");
            if (item.fixedMonthlyCost < 0 || item.costPerOrder < 0) errors.Add($"{id}: custos não podem ser negativos.");
            foreach (var (field, _) in LeverMap)
            {
                float v = Read(item, field);
                if (float.IsNaN(v) || v < 0 || v > 1) errors.Add($"{id}: {field} deve ficar entre 0 e 1 (0% a 100%).");
            }
        }
        // O motor começa toda sessão com Marketing = none e Fidelização = none (MonthPolicies).
        foreach (var policy in doc.items.Select(i => Split(i?.id).policy).Where(p => p != null).Distinct())
        {
            if (!seen.Contains(policy + ".none")) errors.Add($"{policy}: a opção \"{policy}.none\" é obrigatória (é a escolha inicial de toda sessão).");
            if (doc.items.Count(i => Split(i?.id).policy == policy) < 2) errors.Add($"{policy}: cadastre ao menos 2 opções.");
        }
        return errors;
    }

    /// Substitui as opções de Marketing e Fidelização da lista do asset pelas do admin, na ordem do admin.
    /// As outras 6 políticas ficam como estão. Devolve o que mudou, para o diálogo de confirmação.
    public static List<string> Apply(List<PolicyOptionConfig> target, PolicyAdminDocument doc)
    {
        if (target == null) throw new ArgumentNullException(nameof(target));
        var errors = Validate(doc);
        if (errors.Count > 0) throw new InvalidOperationException(string.Join("\n", errors));

        var log = new List<string>();
        var incomingPolicies = doc.items.Select(i => Split(i.id).policy).Distinct().ToList();
        foreach (var policy in incomingPolicies)
        {
            var previous = target.Where(o => o.policyId == policy).ToList();
            int insertAt = previous.Count > 0 ? target.IndexOf(previous[0]) : target.Count;
            target.RemoveAll(o => o.policyId == policy);

            var created = new List<PolicyOptionConfig>();
            foreach (var item in doc.items.Where(i => Split(i.id).policy == policy))
            {
                string optionId = Split(item.id).option;
                var old = previous.FirstOrDefault(o => o.optionId == optionId);
                var config = new PolicyOptionConfig
                {
                    policyId = policy, optionId = optionId, label = item.label.Trim(),
                    summary = (item.summary ?? "").Trim(),
                    implications = (item.implications ?? new List<PolicyAdminText>())
                        .Select(t => t?.text?.Trim()).Where(t => !string.IsNullOrEmpty(t)).ToList(),
                    fixedMonthlyCost = item.fixedMonthlyCost, costPerOrder = item.costPerOrder,
                    assetValueRate = old?.assetValueRate ?? 0,
                    // alavancas que o admin não controla (nenhuma hoje) são mantidas
                    levers = (old?.levers ?? new List<LeverConfig>())
                        .Where(l => LeverMap.All(m => m.lever != l.key)).Select(l => new LeverConfig { key = l.key, value = l.value }).ToList()
                };
                foreach (var (field, lever) in LeverMap)
                {
                    float value = Read(item, field);
                    if (value != 0) config.levers.Add(new LeverConfig { key = lever, value = value });
                }
                log.Add(old == null ? $"+ {item.id} (nova opção)" : Describe(old, config));
                created.Add(config);
            }
            foreach (var removed in previous.Where(o => created.All(c => c.optionId != o.optionId)))
                log.Add($"- {policy}.{removed.optionId} (removida)");
            target.InsertRange(Math.Min(insertAt, target.Count), created);
        }
        return log.Where(l => l != null).ToList();
    }

    private static string Describe(PolicyOptionConfig before, PolicyOptionConfig after)
    {
        var changes = new List<string>();
        if (before.label != after.label) changes.Add("nome");
        if ((before.summary ?? "") != after.summary) changes.Add("resumo");
        if (!(before.implications ?? new List<string>()).SequenceEqual(after.implications)) changes.Add("implicações");
        if (before.fixedMonthlyCost != after.fixedMonthlyCost || before.costPerOrder != after.costPerOrder) changes.Add("custos");
        string Levers(PolicyOptionConfig c) => string.Join(";", (c.levers ?? new List<LeverConfig>()).OrderBy(l => l.key).Select(l => l.key + "=" + l.value));
        if (Levers(before) != Levers(after)) changes.Add("efeitos");
        return changes.Count == 0 ? null : $"~ {after.policyId}.{after.optionId}: {string.Join(", ", changes)}";
    }

    public static List<PolicyOptionConfig> Copy(IEnumerable<PolicyOptionConfig> source)
        => (source ?? Enumerable.Empty<PolicyOptionConfig>()).Select(o => new PolicyOptionConfig
        {
            policyId = o.policyId, optionId = o.optionId, label = o.label, summary = o.summary,
            implications = new List<string>(o.implications ?? new List<string>()),
            fixedMonthlyCost = o.fixedMonthlyCost, costPerOrder = o.costPerOrder, assetValueRate = o.assetValueRate,
            levers = (o.levers ?? new List<LeverConfig>()).Select(l => new LeverConfig { key = l.key, value = l.value }).ToList()
        }).ToList();

    /// Caminho inverso: gera o JSON do admin a partir do asset (para começar o admin com o que o jogo já usa).
    public static PolicyAdminDocument FromConfig(IEnumerable<PolicyOptionConfig> source, string updatedAt)
    {
        var doc = new PolicyAdminDocument { updatedAt = updatedAt };
        foreach (var o in source.Where(o => Policies.Contains(o.policyId)).OrderBy(o => Array.IndexOf(Policies, o.policyId)))
        {
            var item = new PolicyAdminItem
            {
                id = o.policyId + "." + o.optionId, label = o.label, summary = o.summary ?? "",
                implications = (o.implications ?? new List<string>()).Select(t => new PolicyAdminText { text = t }).ToList(),
                fixedMonthlyCost = o.fixedMonthlyCost, costPerOrder = o.costPerOrder
            };
            foreach (var (field, lever) in LeverMap)
                Write(item, field, (o.levers ?? new List<LeverConfig>()).Where(l => l.key == lever).Sum(l => l.value));
            doc.items.Add(item);
        }
        return doc;
    }
}
