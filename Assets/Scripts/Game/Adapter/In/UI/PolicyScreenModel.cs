// Game/Adapter/In/UI/PolicyScreenModel.cs
// Textos da tela "Políticas do mês". Classe sem UnityEngine: os testes rodam fora do Unity.
//
// O aluno escolhe só Marketing e Fidelização. As outras 6 políticas continuam no motor com os
// valores padrão do MonthPolicies (fornecedor padrão, pagamento à vista, manutenção corretiva,
// estoque médio, remuneração de mercado, sem treinamento).
//
// Os textos de cada opção (resumo e implicações) são definidos pelo pessoal de ADM no admin ou na
// planilha (admin-data/policies.json) e chegam aqui pelo SimulationConfig.asset. Custo e efeito
// numérico são calculados dos próprios números da opção, para nunca ficarem diferentes do motor.
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Game.Domain.Simulation;

namespace Game.Adapter.In.UI
{
    public static class PolicyScreenModel
    {
        /// Políticas que aparecem para o aluno, na ordem da tela.
        public static readonly string[] PlayerFacing = { "marketing", "loyalty" };

        /// Satisfação usada no exemplo da fidelização (0 a 100; 50 é neutro no motor).
        public const double LoyaltyExampleSatisfaction = 70;

        private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

        public sealed class Card
        {
            public string PolicyId, OptionId, Label, Cost, Effect;
        }

        public static bool IsPlayerFacing(string policyId) => PlayerFacing.Contains(policyId);

        public static string Title(string policyId) => policyId switch
        {
            "marketing" => "Marketing",
            "loyalty" => "Fidelização",
            "supplier" => "Fornecedor",
            "supplierPayment" => "Pagamento",
            "maintenance" => "Manutenção",
            "stock" => "Estoque",
            "pay" => "Salários",
            "training" => "Treinamento",
            _ => policyId
        };

        /// Cópia das políticas com as escolhas do aluno e as demais no padrão.
        /// Uma sessão antiga pode ter fornecedor premium gravado; como a tela não mostra mais essa
        /// política, o aluno não teria como ver nem desfazer. Por isso ela volta ao padrão.
        public static MonthPolicies KeepOnlyPlayerFacing(MonthPolicies current)
        {
            var result = new MonthPolicies();
            if (current == null) return result;
            foreach (var id in PlayerFacing) result.Set(id, current.Get(id));
            return result;
        }

        public static string Money(double value) => value.ToString("C", Pt);

        private static string Percent(double fraction) => (fraction * 100).ToString("0.#", Pt) + "%";

        public static string CostText(PolicyOption o)
        {
            var parts = new List<string>();
            if (o.FixedMonthlyCost > 0) parts.Add(Money(o.FixedMonthlyCost) + " por mês");
            if (o.CostPerOrder > 0) parts.Add(Money(o.CostPerOrder) + " por pedido");
            if (o.AssetValueRate > 0) parts.Add(Percent(o.AssetValueRate) + " dos equipamentos");
            return parts.Count == 0 ? "Sem custo" : string.Join(" + ", parts);
        }

        private static double Lever(PolicyOption o, string key) => o.Levers.Where(l => l.Key == key).Sum(l => l.Value);

        /// Efeito numérico da opção, lido das alavancas que o motor usa.
        public static string EffectText(PolicyOption o, SimulationConstants k)
        {
            if (o.PolicyId == "loyalty")
            {
                double baseStrength = k?.LoyaltyBaseStrength ?? 0.3;
                double strength = baseStrength + Lever(o, LeverKeys.LoyaltyStrength);
                double factor = MarketModel.LoyaltyFactor(strength, LoyaltyExampleSatisfaction) - 1;
                return $"Com satisfação {LoyaltyExampleSatisfaction:0}: demanda +{Percent(factor)}";
            }
            if (o.PolicyId == "marketing")
            {
                double gain = Lever(o, LeverKeys.MarketingMaxGain), reach = Lever(o, LeverKeys.MarketingReach);
                if (gain <= 0 && reach <= 0) return "Sem efeito na demanda";
                var parts = new List<string>();
                if (gain > 0) parts.Add("Demanda até +" + Percent(gain));
                if (reach > 0) parts.Add("outros públicos +" + Percent(reach));
                return string.Join(" · ", parts);
            }
            return "";
        }

        public static List<Card> Cards(string policyId, IReadOnlyList<PolicyOption> options, SimulationConstants k)
            => (options ?? new List<PolicyOption>()).Select(o => new Card
            {
                PolicyId = policyId, OptionId = o.OptionId, Label = o.Label,
                Cost = CostText(o), Effect = EffectText(o, k)
            }).ToList();

        /// Texto do quadro "O que muda": resumo e implicações escritas pelo pessoal de ADM.
        /// Sem texto cadastrado, mostra custo e efeito para o quadro nunca ficar vazio.
        public static List<string> Details(PolicyOption o, SimulationConstants k)
        {
            var lines = new List<string>();
            if (o == null) return lines;
            var implications = (o.Implications ?? new List<string>()).Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim()).ToList();
            if (implications.Count == 0)
            {
                implications.Add("Custo: " + CostText(o) + ".");
                string effect = EffectText(o, k);
                if (effect.Length > 0) implications.Add(effect + ".");
            }
            lines.AddRange(implications);
            return lines;
        }

        /// Rodapé: quanto as escolhas custam no mês.
        public static string TotalText(IEnumerable<PolicyOption> chosen)
        {
            var list = (chosen ?? Enumerable.Empty<PolicyOption>()).Where(o => o != null).ToList();
            double fixedCost = list.Sum(o => o.FixedMonthlyCost), perOrder = list.Sum(o => o.CostPerOrder);
            string text = "Custo das políticas no mês: " + Money(fixedCost);
            if (perOrder > 0) text += " + " + Money(perOrder) + " por pedido";
            return text;
        }
    }
}
