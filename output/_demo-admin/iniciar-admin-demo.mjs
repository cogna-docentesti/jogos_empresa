// Demonstração local do admin: porta 3100, sem senha, dados numa CÓPIA (output/_demo-admin/dados).
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const here = path.dirname(fileURLToPath(import.meta.url));
process.env.PORT = '3100';
process.env.STORAGE = 'file';
process.env.DATA_DIR = path.join(here, 'dados');
process.env.ADMIN_PASSWORD = '';            // vazio e definido: o .env não sobrescreve
await import('../../admin/server/index.js');
