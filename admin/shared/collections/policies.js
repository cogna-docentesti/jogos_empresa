/**
 * Colecao "policies" -> politicas do mes que o aluno escolhe (Marketing e Fidelizacao).
 *
 * Espelha:
 *   Assets/Scripts/Data/ScriptableObjects/Simulation/SimulationConfigAsset.cs (PolicyOptionConfig)
 *   Assets/Editor/Simulation/PolicyAdminSync.cs (mesmas regras de validacao)
 *
 * O pessoal de ADM define aqui, ou na planilha (botoes "Baixar planilha" / "Importar planilha"),
 * as consequencias de cada opcao: o texto que o aluno le e os numeros que o motor usa.
 * Percentuais ficam gravados como fracao (0.05 = 5%), igual ao motor.
 */
const ID_PATTERN = {
  regex: /^(marketing|loyalty)\.[a-z0-9]+(_[a-z0-9]+)*$/,
  message: 'use marketing.<opção> ou loyalty.<opção>, com letras minúsculas, números e "_". Ex.: marketing.medium',
};

export const POLICY_LABELS = { marketing: 'Marketing', loyalty: 'Fidelização' };
export const policyOf = (id) => String(id ?? '').split('.')[0];

const percent = (key, label, help) => ({
  key, label, type: 'number', default: 0, min: 0, max: 1, step: 0.01, display: 'percent', width: 'third', help,
});

/** Efeitos no motor. "appliesTo" diz em qual politica o numero vale. */
export const EFFECT_FIELDS = [
  { ...percent('marketingMaxGain', 'Ganho máximo de demanda', 'Quanto a demanda pode subir quando a marca já é bem lembrada. Ex.: 15% = demanda até 15% maior.'), appliesTo: 'marketing', lever: 'marketing.maxGain' },
  { ...percent('marketingReach', 'Alcance de outros públicos', 'Melhora o encaixe com públicos que não são o alvo do restaurante. Ex.: 8%.'), appliesTo: 'marketing', lever: 'marketing.reach' },
  { ...percent('marketingInvestment', 'Reforço da lembrança de marca', 'Quanto a lembrança da marca sobe no mês em que a opção está ativa (sem reforço, ela perde 15% ao mês). Ex.: 35%.'), appliesTo: 'marketing', lever: 'marketing.investment' },
  { ...percent('loyaltyStrength', 'Força do programa', 'Soma à força base da fidelização (30%). Amplia o efeito da satisfação na demanda, para cima e para baixo. Ex.: 40%.'), appliesTo: 'loyalty', lever: 'loyalty.strength' },
];

const formatMoney = (v) => (typeof v === 'number' ? v.toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' }) : '');

export default {
  name: 'policies',
  label: 'Políticas do mês',
  singular: 'opção de política',
  gender: 'f',
  idField: 'id',
  titleField: 'label',
  description:
    'Consequências de cada opção de Marketing e Fidelização mostradas ao aluno na tela "Políticas do mês" e usadas pelo motor. '
    + 'Edite aqui ou pela planilha: Baixar planilha, preencher as células amarelas e Importar planilha.',

  unity: {
    scriptableObject: 'SimulationConfig (lista policies)',
    assetFile: 'Assets/Resources/Simulation/SimulationConfig.asset',
    importerMenu: 'Tools > Jogo > Políticas > Importar do Admin',
  },

  sections: [
    {
      title: 'Identificação',
      fields: [
        {
          key: 'id', label: 'ID', type: 'string', required: true, pattern: ID_PATTERN, mono: true, width: 'half',
          placeholder: 'ex.: marketing.medium',
          help: 'Política + opção. A opção "none" de cada política é obrigatória: é a escolha inicial de toda sessão.',
        },
        { key: 'label', label: 'Nome na tela', type: 'string', required: true, maxLength: 40, width: 'half', placeholder: 'ex.: Marketing médio' },
        {
          key: 'summary', label: 'Resumo: o que é', type: 'text', rows: 2, maxLength: 160, width: 'full',
          placeholder: 'ex.: Campanha regular em redes sociais e parcerias com o comércio do entorno.',
          help: 'Uma frase que explica a opção. Aparece no quadro "O que muda com suas escolhas".',
        },
      ],
    },
    {
      title: 'Implicações para o aluno',
      fields: [
        {
          key: 'implications', label: 'Implicações', type: 'list', minItems: 1, maxItems: 3, width: 'full', reorderable: true,
          itemLabel: (_item, index) => `Implicação ${index + 1}`,
          addLabel: 'Adicionar implicação',
          help: 'Consequências da escolha, em linguagem de gestão (vantagens, riscos, quando compensa). Até 3, com até 140 caracteres cada. '
            + 'Custo e efeito numérico já aparecem no cartão da opção, calculados dos campos abaixo.',
          item: { fields: [{ key: 'text', label: 'Texto', type: 'text', rows: 2, maxLength: 140, required: true, width: 'full' }] },
        },
      ],
    },
    {
      title: 'Custos',
      fields: [
        { key: 'fixedMonthlyCost', label: 'Custo fixo mensal (R$)', type: 'number', default: 0, min: 0, step: 100, display: 'currency', width: 'half', help: 'Pago no dia 1 do mês. Entra em Marketing na DRE.' },
        { key: 'costPerOrder', label: 'Custo por pedido (R$)', type: 'number', default: 0, min: 0, step: 0.1, display: 'currency', width: 'half', help: 'Cobrado por pedido atendido (ex.: brinde do cartão fidelidade).' },
      ],
    },
    {
      title: 'Efeitos no motor: Marketing',
      visibleWhen: (item) => policyOf(item.id) !== 'loyalty',
      hiddenHint: 'Estes efeitos valem só para opções de Marketing.',
      fields: EFFECT_FIELDS.filter((f) => f.appliesTo === 'marketing'),
    },
    {
      title: 'Efeitos no motor: Fidelização',
      visibleWhen: (item) => policyOf(item.id) !== 'marketing',
      hiddenHint: 'Este efeito vale só para opções de Fidelização.',
      fields: EFFECT_FIELDS.filter((f) => f.appliesTo === 'loyalty'),
    },
  ],

  columns: [
    { key: 'id', label: 'ID', mono: true },
    { key: 'policy', label: 'Política', value: (item) => POLICY_LABELS[policyOf(item.id)] ?? '' },
    { key: 'label', label: 'Nome na tela' },
    { key: 'fixedMonthlyCost', label: 'Custo fixo', align: 'right', value: (item) => formatMoney(item.fixedMonthlyCost) },
    { key: 'costPerOrder', label: 'Por pedido', align: 'right', value: (item) => (item.costPerOrder ? formatMoney(item.costPerOrder) : '') },
    { key: 'implications', label: 'Implicações', align: 'center', value: (item) => String(item.implications?.length ?? 0) },
  ],

  searchKeys: ['id', 'label', 'summary'],

  rules(item) {
    const issues = [];
    const policy = policyOf(item.id);
    for (const field of EFFECT_FIELDS) {
      if (field.appliesTo !== policy && Number(item[field.key]) !== 0 && POLICY_LABELS[policy]) {
        issues.push({ level: 'warning', path: field.key, message: `${field.label} não vale para ${POLICY_LABELS[policy]} e será ignorado.` });
      }
    }
    if (policy === 'marketing' && !item.id.endsWith('.none') && item.fixedMonthlyCost === 0) {
      issues.push({ level: 'warning', path: 'fixedMonthlyCost', message: 'Opção de marketing sem custo: confirme se é intencional.' });
    }
    return issues;
  },

  /** Regras do conjunto: o motor comeca toda sessao com marketing.none e loyalty.none. */
  catalogRules(items) {
    const issues = [];
    for (const policy of Object.keys(POLICY_LABELS)) {
      const options = items.filter((i) => policyOf(i.id) === policy);
      if (!options.some((i) => i.id === `${policy}.none`)) {
        issues.push({ level: 'error', path: null, message: `${POLICY_LABELS[policy]}: a opção "${policy}.none" é obrigatória.` });
      }
      if (options.length < 2) {
        issues.push({ level: 'error', path: null, message: `${POLICY_LABELS[policy]}: cadastre ao menos 2 opções.` });
      }
    }
    return issues;
  },

  /**
   * Planilha para o pessoal de ADM. As colunas sao lidas pelo TITULO (a ordem pode mudar).
   * kind: id | derived (so leitura) | text | implication | currency | percent
   */
  spreadsheet: {
    fileName: 'politicas-implicacoes.xlsx',
    sheet: 'Políticas',
    columns: [
      { header: 'ID (não alterar)', key: 'id', kind: 'id', width: 20 },
      { header: 'Política', key: 'policy', kind: 'derived', width: 13, value: (item) => POLICY_LABELS[policyOf(item.id)] ?? '' },
      { header: 'Nome na tela', key: 'label', kind: 'text', width: 22, maxLength: 40 },
      { header: 'Resumo: o que é', key: 'summary', kind: 'text', width: 40, maxLength: 160 },
      { header: 'Implicação 1', kind: 'implication', index: 0, width: 42, maxLength: 140 },
      { header: 'Implicação 2', kind: 'implication', index: 1, width: 42, maxLength: 140 },
      { header: 'Implicação 3', kind: 'implication', index: 2, width: 42, maxLength: 140 },
      { header: 'Custo fixo mensal (R$)', key: 'fixedMonthlyCost', kind: 'currency', width: 15 },
      { header: 'Custo por pedido (R$)', key: 'costPerOrder', kind: 'currency', width: 15 },
      ...EFFECT_FIELDS.map((f) => ({
        header: `${POLICY_LABELS[f.appliesTo]}: ${f.label.toLowerCase()} (%)`, key: f.key, kind: 'percent', width: 18, appliesTo: f.appliesTo, help: f.help,
      })),
    ],
  },
};
