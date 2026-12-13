// Guards the "R6 join fixed script grants" section of capability-ledger.md against typos.
// Usage: node check-join.mjs
// Fails when a REST route id or a REST key named in the join table is not in R2-rest-ledger.md,
// or when the table does not name all 27 grants of ScriptCapabilityBroker.cs.
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const ledger = readFileSync(join(here, 'R2-rest-ledger.md'), 'utf8');
const table = readFileSync(join(here, 'capability-ledger.md'), 'utf8')
  .split('\n## R6 join fixed script grants')[1]
  .split('\n## Domain drafts')[0];
const broker = readFileSync(
  join(here, '../../../../server/src/NomNomzBot.Infrastructure/CustomCode/ScriptCapabilityBroker.cs'),
  'utf8',
);

const problems = [];
const grants = [...broker.matchAll(/new\("([a-zA-Z.]+)", "(?:low|tos)", FeatureGate/g)].map((m) => m[1]);
console.log(`grants in broker: ${grants.length}`);
if (grants.length !== 27) problems.push(`broker has ${grants.length} fixed grants, expected 27`);

const rows = table.split('\n').filter((l) => l.startsWith('| `'));
for (const g of grants) {
  if (!rows.some((r) => r.split('|')[1].includes(`\`${g}\``))) problems.push(`grant not in table: ${g}`);
}

const ledgerIds = new Set([...ledger.matchAll(/^\| ([a-z_0-9]+\.[a-z_0-9]+) \|/gm)].map((m) => m[1]));
const ledgerKeys = new Set([...ledger.matchAll(/rbac:([a-z:_.\-]+)/g)].map((m) => m[1]));
for (const r of rows) {
  const cells = r.split('|').map((c) => c.trim());
  for (const id of [...cells[4].matchAll(/`([a-z_0-9]+\.[a-z_0-9]+)`/g)].map((m) => m[1])) {
    if (!ledgerIds.has(id)) problems.push(`route id not in ledger: ${id} (row ${cells[1]})`);
  }
  for (const k of [...cells[5].matchAll(/`([a-z:_.\-]+)`/g)].map((m) => m[1])) {
    if (!ledgerKeys.has(k)) problems.push(`REST key not in ledger: ${k} (row ${cells[1]})`);
  }
}
for (const p of problems) console.log(`FAIL ${p}`);
console.log(problems.length ? `${problems.length} problem(s)` : 'join table OK');
process.exit(problems.length ? 1 : 0);
