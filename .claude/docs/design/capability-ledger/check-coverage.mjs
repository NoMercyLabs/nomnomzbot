// Coverage check for the capability ledger (R2 to R4).
// Usage: node check-coverage.mjs
// Fails (exit 1) when a REST route of R2-rest-ledger.md has no domain draft,
// when a route id appears twice, or when the route total changes unnoticed.
import { readFileSync, readdirSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const ledger = readFileSync(join(here, 'R2-rest-ledger.md'), 'utf8').split('\n');
const draftDir = join(here, 'domains');
const drafts = readdirSync(draftDir)
  .filter((f) => f.endsWith('.md'))
  .map((f) => ({ f, text: readFileSync(join(draftDir, f), 'utf8') }));

// A draft may spell a domain with a space or hyphen instead of an underscore.
const ALIASES = { pick_lists: ['picklist'] };
// CONTROL_FAKE_DOMAIN=name adds a domain no draft knows: the negative control.
const FAKE = process.env.CONTROL_FAKE_DOMAIN;

let domain = '';
const ids = new Map();
const perDomain = new Map();
for (const line of ledger) {
  const h = /^## ([a-z_0-9]+) \(/.exec(line);
  if (h) {
    domain = h[1];
    perDomain.set(domain, 0);
    continue;
  }
  const r = /^\| ([a-z_0-9]+\.[a-z_0-9]+) \|/.exec(line);
  if (!r || r[1] === 'id') continue;
  ids.set(r[1], (ids.get(r[1]) ?? 0) + 1);
  perDomain.set(domain, (perDomain.get(domain) ?? 0) + 1);
}

if (FAKE) perDomain.set(FAKE, 0);
const problems = [];
for (const [id, n] of ids) if (n > 1) problems.push(`duplicate route id: ${id}`);
for (const d of perDomain.keys()) {
  const names = [d, ...(ALIASES[d] ?? [])];
  const found = drafts.some((x) => names.some((n) => x.text.includes(n)));
  if (!found) problems.push(`domain without a draft: ${d}`);
}
const total = [...perDomain.values()].reduce((a, b) => a + b, 0);
console.log(`domains ${perDomain.size}, route rows ${total}, unique ids ${ids.size}`);
if (total !== 996) problems.push(`route total ${total}, expected 996 (update on purpose)`);
for (const p of problems) console.log(`FAIL ${p}`);
console.log(`unmapped (domain level): ${problems.filter((p) => p.startsWith('domain')).length}`);
process.exit(problems.length ? 1 : 0);
