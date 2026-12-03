import { writeXlsx, readXlsx, columnName, STYLE } from '../spreadsheet/xlsx.js';

/**
 * Conversao entre uma colecao do admin e a planilha que o pessoal de ADM preenche.
 * A colecao descreve as colunas em schema.spreadsheet (ver shared/collections/policies.js).
 * A planilha e lida pelos TITULOS das colunas, entao reordenar colunas nao quebra a importacao.
 */

const policyOf = (id) => String(id ?? '').split('.')[0];
const normalize = (text) => String(text ?? '').normalize('NFD').replace(/[̀-ͯ]/g, '').trim().toLowerCase();
const FIRST_DATA_ROW = 2;
const EXTRA_ROWS = 20; // linhas vazias com validacao, para novas opcoes

function instructions(schema) {
  const sheet = schema.spreadsheet;
  const rows = [];
  const merges = [];
  // linha de texto corrido: ocupa as duas colunas
  const line = (text, s = STYLE.body, height) => {
    rows.push({ height, cells: [{ v: text, s }, { v: null, s }] });
    merges.push(`A${rows.length}:B${rows.length}`);
  };
  const pair = (a, b) => rows.push({ cells: [{ v: a, s: STYLE.bold }, { v: b, s: STYLE.body }] });

  line(`Como preencher: ${schema.label}`, STYLE.title, 24);
  line('Esta planilha define as consequências de cada opção que o aluno vê na tela "Políticas do mês" do jogo e os números que o motor usa.');
  line('');
  line('Legenda', STYLE.bold);
  rows.push({ cells: [{ v: 'Amarelo', s: STYLE.input }, { v: 'Célula para preencher ou alterar.', s: STYLE.body }] });
  rows.push({ cells: [{ v: 'Cinza', s: STYLE.locked }, { v: 'Não alterar (identificação) ou não se aplica àquela política.', s: STYLE.body }] });
  line('');
  line('Passo a passo', STYLE.bold);
  line(`1. Preencha a aba "${sheet.sheet}". Exemplo de linha preenchida: marketing.medium (Marketing médio).`);
  line('2. Salve o arquivo no formato .xlsx (Excel, LibreOffice ou Google Planilhas > Fazer download > .xlsx).');
  line(`3. No portal admin, abra "${schema.label}" e clique em "Importar planilha". Se houver erro, nada é importado e o portal mostra a linha e o motivo.`);
  line(`4. No Unity: ${schema.unity?.importerMenu ?? ''}.`);
  line('');
  line('Colunas', STYLE.bold);
  for (const col of sheet.columns) {
    const explain = {
      id: 'Política e opção, separadas por ponto. Para criar uma opção nova, use uma linha vazia com marketing.<nome> ou loyalty.<nome> (letras minúsculas, números e "_"). As opções marketing.none e loyalty.none são obrigatórias.',
      derived: 'Preenchida pelo portal a partir do ID. Não é lida na importação.',
      text: col.key === 'label' ? `Nome do cartão na tela do jogo (até ${col.maxLength} caracteres).` : `Frase que explica a opção (até ${col.maxLength} caracteres).`,
      implication: `Consequência da escolha: vantagens, riscos, quando compensa (até ${col.maxLength} caracteres). Deixe em branco se não precisar. Pelo menos a Implicação 1 é obrigatória.`,
      currency: col.key === 'costPerOrder' ? 'Valor cobrado por pedido atendido. 0 se não houver.' : 'Valor pago no dia 1 de cada mês em que a opção estiver escolhida. 0 se não houver.',
      percent: `${col.help ?? ''} Digite com o símbolo %. Vale só para ${col.appliesTo === 'marketing' ? 'Marketing' : 'Fidelização'}.`,
    }[col.kind];
    pair(col.header, explain);
  }
  line('');
  line('Regras', STYLE.bold);
  line('Valores em porcentagem ficam entre 0% e 100%. Custos não podem ser negativos.');
  line('O cartão de cada opção no jogo já mostra o custo e o efeito numérico. As implicações devem explicar o que esses números significam para a gestão.');
  return { name: 'Como preencher', columns: [{ width: 34 }, { width: 110 }], rows, merges };
}

export function buildWorkbook(schema, items) {
  const sheet = schema.spreadsheet;
  if (!sheet) throw new Error(`A coleção "${schema.name}" não tem planilha.`);
  const header = { height: 42, cells: sheet.columns.map((c) => ({ v: c.header, s: STYLE.header })) };
  const rows = [header];
  for (const item of items) {
    const policy = policyOf(item.id);
    rows.push({
      cells: sheet.columns.map((col) => {
        switch (col.kind) {
          case 'id': return { v: item.id, s: STYLE.locked };
          case 'derived': return { v: col.value(item), s: STYLE.locked };
          case 'text': return { v: item[col.key] ?? '', s: STYLE.input };
          case 'implication': return { v: item.implications?.[col.index]?.text ?? '', s: STYLE.input };
          case 'currency': return { v: Number(item[col.key]) || 0, s: STYLE.currency };
          case 'percent': return col.appliesTo === policy ? { v: Number(item[col.key]) || 0, s: STYLE.percent } : { v: null, s: STYLE.na };
          default: return { v: null };
        }
      }),
    });
  }
  // linhas extras para novas opcoes (amarelas, com validacao)
  for (let i = 0; i < EXTRA_ROWS; i++) {
    rows.push({ cells: sheet.columns.map((col) => ({ v: null, s: col.kind === 'derived' ? STYLE.locked : col.kind === 'percent' ? STYLE.percent : col.kind === 'currency' ? STYLE.currency : STYLE.input })) });
  }

  const last = rows.length;
  const range = (index) => `${columnName(index)}${FIRST_DATA_ROW}:${columnName(index)}${last}`;
  const validations = [];
  sheet.columns.forEach((col, index) => {
    if (col.kind === 'percent') {
      validations.push({ sqref: range(index), type: 'decimal', operator: 'between', formula1: '0', formula2: '1', prompt: 'Digite em porcentagem, de 0% a 100%. Ex.: 15%', error: 'Use um valor entre 0% e 100%.' });
    } else if (col.kind === 'currency') {
      validations.push({ sqref: range(index), type: 'decimal', operator: 'greaterThanOrEqual', formula1: '0', prompt: 'Valor em reais, sem sinal negativo.', error: 'O custo não pode ser negativo.' });
    } else if ((col.kind === 'text' || col.kind === 'implication') && col.maxLength) {
      validations.push({ sqref: range(index), type: 'textLength', operator: 'lessThanOrEqual', formula1: String(col.maxLength), prompt: `Até ${col.maxLength} caracteres.`, error: `Texto maior que ${col.maxLength} caracteres.` });
    }
  });

  return writeXlsx({
    sheets: [
      { name: sheet.sheet, columns: sheet.columns.map((c) => ({ width: c.width })), rows, freezeRow: 1, validations },
      instructions(schema),
    ],
  });
}

function parseMoney(value) {
  if (value === null || value === undefined || value === '') return 0;
  if (typeof value === 'number') return value;
  const text = String(value).replace(/R\$|\s/g, '');
  const number = Number(text.includes(',') ? text.replace(/\./g, '').replace(',', '.') : text);
  return Number.isFinite(number) ? number : String(value);
}

function parsePercent(value, warn) {
  if (value === null || value === undefined || value === '') return 0;
  let number;
  if (typeof value === 'number') number = value;
  else {
    const text = String(value).trim();
    const n = Number(text.replace('%', '').replace(/\./g, '').replace(',', '.'));
    if (!Number.isFinite(n)) return text;
    number = text.endsWith('%') ? n / 100 : n;
  }
  // "15" digitado numa celula sem formato de % vira 15 (1500%): entende como 15%
  if (number > 1 && number <= 100) { warn(number); number /= 100; }
  return Math.round(number * 10000) / 10000;
}

/**
 * Le a planilha e devolve os itens no formato da colecao (sem gravar nada).
 * @returns { items, warnings: [string] }
 */
export function parseWorkbook(schema, buffer) {
  const sheet = schema.spreadsheet;
  const sheets = readXlsx(buffer);
  const data = sheets.find((s) => normalize(s.name) === normalize(sheet.sheet)) ?? sheets[0];
  if (!data) throw new Error('A planilha não tem abas.');

  const idHeader = normalize(sheet.columns.find((c) => c.kind === 'id').header);
  const headerIndex = data.rows.slice(0, 10).findIndex((row) => row.some((v) => normalize(v) === idHeader));
  if (headerIndex < 0) throw new Error(`Não encontrei a coluna "${sheet.columns[0].header}" na aba "${data.name}". Use a planilha baixada do portal.`);
  const headerRow = data.rows[headerIndex];
  const position = new Map(sheet.columns.map((col) => [col, headerRow.findIndex((v) => normalize(v) === normalize(col.header))]));
  const missing = sheet.columns.filter((c) => c.kind !== 'derived' && position.get(c) < 0).map((c) => c.header);
  if (missing.some((h) => normalize(h) === normalize('Nome na tela'))) throw new Error('A coluna "Nome na tela" não foi encontrada.');

  const warnings = missing.map((h) => `Coluna "${h}" não encontrada: considerada vazia.`);
  const items = [];
  data.rows.slice(headerIndex + 1).forEach((row, offset) => {
    const line = headerIndex + 2 + offset;
    const cell = (col) => (position.get(col) >= 0 ? row[position.get(col)] : null);
    const idCol = sheet.columns.find((c) => c.kind === 'id');
    const id = String(cell(idCol) ?? '').trim();
    if (!id) {
      const filled = sheet.columns.some((c) => c.kind !== 'derived' && c.kind !== 'percent' && c.kind !== 'currency' && String(cell(c) ?? '').trim() !== '');
      if (filled) warnings.push(`Linha ${line}: tem texto mas não tem ID; foi ignorada.`);
      return;
    }
    const policy = policyOf(id);
    const item = { id, implications: [] };
    for (const col of sheet.columns) {
      const value = cell(col);
      switch (col.kind) {
        case 'text': item[col.key] = String(value ?? '').trim(); break;
        case 'implication': {
          const text = String(value ?? '').trim();
          if (text) item.implications.push({ text });
          break;
        }
        case 'currency': item[col.key] = parseMoney(value); break;
        case 'percent':
          item[col.key] = col.appliesTo === policy
            ? parsePercent(value, (n) => warnings.push(`Linha ${line} (${id}): "${col.header}" = ${n} foi lido como ${n}%.`))
            : 0;
          break;
        default: break;
      }
    }
    items.push(item);
  });
  if (items.length === 0) throw new Error(`A aba "${data.name}" não tem nenhuma linha com ID.`);
  return { items, warnings };
}
