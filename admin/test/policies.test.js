import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import policies from '../shared/collections/policies.js';
import { normalizeItem, validateItem, validateCatalog, hasErrors } from '../shared/validation.js';
import { buildWorkbook, parseWorkbook } from '../server/application/spreadsheetService.js';
import { readXlsx, writeXlsx } from '../server/spreadsheet/xlsx.js';
import { CollectionService } from '../server/application/collectionService.js';

const seed = JSON.parse(fs.readFileSync(new URL('../../admin-data/policies.json', import.meta.url), 'utf8'));

class MemoryStorage {
  constructor(doc) { this.doc = structuredClone(doc); this.cacheTtlMs = 0; }
  async read() { return structuredClone(this.doc); }
  async write(_name, doc) { this.doc = structuredClone(doc); }
}

test('dados iniciais das políticas passam na validação e só têm Marketing e Fidelização', () => {
  for (const item of seed.items) {
    const issues = validateItem(policies, normalizeItem(policies, item), { items: seed.items, originalId: item.id });
    assert.ok(!hasErrors(issues), `${item.id}: ${JSON.stringify(issues)}`);
  }
  assert.deepEqual(validateCatalog(policies, seed.items).filter((i) => i.level === 'error'), []);
  assert.deepEqual([...new Set(seed.items.map((i) => i.id.split('.')[0]))], ['marketing', 'loyalty']);
});

test('regras: ID no formato política.opção, até 3 implicações e percentual entre 0 e 1', () => {
  const bad = normalizeItem(policies, {
    id: 'Marketing Alto', label: 'x', implications: [1, 2, 3, 4].map((n) => ({ text: `t${n}` })), marketingReach: 1.5,
  });
  const paths = validateItem(policies, bad).filter((i) => i.level === 'error').map((i) => i.path);
  assert.ok(paths.includes('id'));
  assert.ok(paths.includes('implications'));
  assert.ok(paths.includes('marketingReach'));
  const loyaltyWithMarketing = normalizeItem(policies, { ...seed.items[5], marketingMaxGain: 0.2 });
  assert.ok(validateItem(policies, loyaltyWithMarketing).some((i) => i.level === 'warning' && i.path === 'marketingMaxGain'));
});

test('sem a opção none o conjunto é recusado', () => {
  const errors = validateCatalog(policies, seed.items.filter((i) => i.id !== 'loyalty.none')).filter((i) => i.level === 'error');
  assert.equal(errors.length, 2); // falta none e sobra só 1 opção
});

test('planilha gerada pelo portal volta igual na importação', () => {
  const buffer = buildWorkbook(policies, seed.items);
  const sheets = readXlsx(buffer);
  assert.deepEqual(sheets.map((s) => s.name), ['Políticas', 'Como preencher']);
  assert.equal(sheets[0].rows[0][0], 'ID (não alterar)');
  const { items, warnings } = parseWorkbook(policies, buffer);
  assert.deepEqual(warnings, []);
  assert.deepEqual(items.map((i) => normalizeItem(policies, i)), seed.items.map((i) => normalizeItem(policies, i)));
});

test('planilha salva pelo LibreOffice (textos compartilhados) é lida igual', () => {
  const buffer = fs.readFileSync(new URL('./fixtures/politicas-libreoffice.xlsx', import.meta.url));
  const { items } = parseWorkbook(policies, buffer);
  assert.deepEqual(items.map((i) => normalizeItem(policies, i)), seed.items.map((i) => normalizeItem(policies, i)));
});

test('importação tolera colunas fora de ordem, R$ em texto e 15 digitado no lugar de 15%', () => {
  const header = ['Nome na tela', 'ID (não alterar)', 'Implicação 1', 'Custo fixo mensal (R$)', 'Marketing: ganho máximo de demanda (%)'];
  const rows = [
    header,
    ['Sem divulgação', 'marketing.none', 'Nada', 0, null],
    ['Viral', 'marketing.viral', 'Barato', 'R$ 1.250,50', 15],
    ['', '', '', null, null],
  ].map((r) => ({ cells: r.map((v) => ({ v })) }));
  const buffer = writeXlsx({ sheets: [{ name: 'Políticas', rows }] });
  const { items, warnings } = parseWorkbook(policies, buffer);
  assert.equal(items.length, 2);
  assert.equal(items[1].fixedMonthlyCost, 1250.5);
  assert.equal(items[1].marketingMaxGain, 0.15);
  assert.ok(warnings.some((w) => w.includes('15%')));
  assert.ok(warnings.some((w) => w.includes('Resumo')), 'coluna ausente gera aviso');
});

test('serviço: importar planilha substitui a coleção e recusa planilha sem a opção none', async () => {
  const service = new CollectionService(new MemoryStorage(seed));
  const changed = structuredClone(seed.items);
  changed[2].label = 'Marketing regional';
  const ok = await service.importSpreadsheet('policies', buildWorkbook(policies, changed));
  assert.equal(ok.count, 6);
  assert.equal((await service.get('policies', 'marketing.medium')).label, 'Marketing regional');

  const broken = buildWorkbook(policies, seed.items.filter((i) => i.id !== 'marketing.none'));
  await assert.rejects(() => service.importSpreadsheet('policies', broken), (err) => err.status === 422);
  assert.equal((await service.list('policies')).items.length, 6, 'nada foi gravado');

  await assert.rejects(() => service.importSpreadsheet('policies', Buffer.from('não é planilha')), (err) => err.status === 422);
  const exported = await service.exportSpreadsheet('policies');
  assert.equal(exported.fileName, 'politicas-implicacoes.xlsx');
});

test('ID e campos de efeito batem com o importador do Unity (PolicyAdminSync.cs)', () => {
  const cs = fs.readFileSync(new URL('../../Assets/Editor/Simulation/PolicyAdminSync.cs', import.meta.url), 'utf8');
  for (const key of ['marketingMaxGain', 'marketingReach', 'marketingInvestment', 'loyaltyStrength']) {
    assert.ok(cs.includes(`("${key}", "`), `${key} precisa existir no LeverMap do C#`);
  }
  assert.ok(cs.includes('^(marketing|loyalty)\\\\.[a-z0-9]+(_[a-z0-9]+)*$'));
});
