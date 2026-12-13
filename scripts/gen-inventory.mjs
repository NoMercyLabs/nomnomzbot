// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

// Regenerates .claude/docs/design/INVENTORY.md: one row per markdown file under .claude
// (worktrees excluded): path, purpose (the file's first H1), who reads it.
// Usage: node scripts/gen-inventory.mjs

import { readFileSync, readdirSync, statSync, writeFileSync } from 'node:fs';
import { dirname, join, relative, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const claude = join(root, '.claude');

const READERS = [
  [/^\.claude\/skills\//, 'the Claude skill loader, when the skill name matches the task'],
  [/^\.claude\/agents\//, 'the agent runner, when that agent type is dispatched'],
  [/^\.claude\/docs\/reference/, 'sessions on demand (Grimoira indexes it); linked from CLAUDE.md'],
  [/\/capability-ledger\//, 'check-coverage.mjs, check-join.mjs, check-actions.mjs and capability work'],
  [/parity-ledger\.md$/, 'scripts/check-parity-ledger.py and parity slices'],
  [/benchmarks\.md$/, 'scripts/check-benchmark-ledger.py and benchmark work'],
  [/\/spec\//, 'builders of that area; mapped from design/README.md'],
  [/SHORTCOMINGS-EXECUTION-PLAN\.md$/, 'every session (the work queue) and the plan check scripts'],
  [/design\/(README|INVENTORY)\.md$/, 'every session that looks for a design document'],
  [/design\//, 'sessions that work on the named area; Grimoira indexes it'],
  [/^\.claude\/[^/]+\.md$/, 'Claude Code sessions in this repo'],
];

function walk(dir) {
  return readdirSync(dir).flatMap((name) => {
    const path = join(dir, name);
    if (statSync(path).isDirectory()) return name === 'worktrees' || name === 'node_modules' ? [] : walk(path);
    return name.endsWith('.md') ? [path] : [];
  });
}

const rows = walk(claude)
  .map((path) => relative(root, path).split(sep).join('/'))
  .sort()
  .map((rel) => {
    const lines = readFileSync(join(root, rel), 'utf8').split('\n');
    const h1 = lines.find((l) => /^# /.test(l)) ?? rel;
    const purpose = h1.replace(/^# /, '').replaceAll('|', '/');
    const reader = READERS.find(([pattern]) => pattern.test(rel))?.[1] ?? 'sessions that work on the named area';
    return `| \`${rel}\` | ${purpose} | ${reader} |`;
  });

const out = `# Inventory of markdown files under .claude

This table is generated: run \`node scripts/gen-inventory.mjs\` after adding, moving or removing a markdown file under \`.claude\` (worktrees excluded). Do not edit the rows by hand. ${rows.length} files.

| path | purpose | read by |
|---|---|---|
${rows.join('\n')}
`;
writeFileSync(join(claude, 'docs/design/INVENTORY.md'), out);
console.log(`wrote ${rows.length} rows`);
