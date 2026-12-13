// Recounts pipeline actions per area and compares with the R6 join actions table in capability-ledger.md.
// Usage: node check-actions.mjs
import { readFileSync, readdirSync, statSync } from 'node:fs';
import { dirname, join, relative, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const infra = join(here, '../../../../server/src/NomNomzBot.Infrastructure');
const doc = readFileSync(join(here, 'capability-ledger.md'), 'utf8');

function walk(dir) {
  return readdirSync(dir).flatMap((n) => {
    const p = join(dir, n);
    return statSync(p).isDirectory() ? walk(p) : p.endsWith('.cs') ? [p] : [];
  });
}

const counts = {};
for (const f of walk(infra)) {
  const n = [...readFileSync(f, 'utf8').matchAll(/ActionType\s*=>\s*"[a-z_0-9]+"/g)].length;
  if (!n) continue;
  const area = relative(infra, f).split(sep)[0];
  counts[area] = (counts[area] ?? 0) + n;
}
const alias = { Platform: 'Platform (core flow)' };
const block = doc.split('<!-- areas:start -->')[1].split('<!-- areas:end -->')[0];
const documented = {};
for (const l of block.split('\n').filter((x) => x.startsWith('| ') && !x.startsWith('| area') && !x.startsWith('|---'))) {
  const c = l.split('|').map((x) => x.trim());
  documented[c[1].replace(/ \(folder\)/, '')] = Number(c[2]);
}
const problems = [];
let total = 0;
for (const [a, n] of Object.entries(counts)) {
  total += n;
  const d = documented[alias[a] ?? a];
  if (d !== n) problems.push(`${a}: source ${n}, doc ${d}`);
}
for (const a of Object.keys(documented)) {
  if (!Object.keys(counts).some((c) => (alias[c] ?? c) === a)) problems.push(`doc area not in source: ${a}`);
}
console.log(`areas ${Object.keys(counts).length}, actions ${total}`);
for (const p of problems) console.log(`FAIL ${p}`);
console.log(problems.length ? `${problems.length} problem(s)` : 'actions table OK');
process.exit(problems.length ? 1 : 0);
