/**
 * Gera a planilha que o pessoal de ADM preenche, a partir dos dados atuais do admin.
 *   npm run planilha            -> ../admin-data/politicas-implicacoes.xlsx
 * E a mesma planilha do botao "Baixar planilha" do portal.
 */
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import policies from '../shared/collections/policies.js';
import { buildWorkbook } from '../server/application/spreadsheetService.js';

const here = path.dirname(fileURLToPath(import.meta.url));
const dataDir = path.resolve(here, '../../admin-data');
const doc = JSON.parse(fs.readFileSync(path.join(dataDir, 'policies.json'), 'utf8'));
const target = path.join(dataDir, policies.spreadsheet.fileName);
fs.writeFileSync(target, buildWorkbook(policies, doc.items));
console.log(`Planilha gerada: ${target} (${doc.items.length} opções)`);
