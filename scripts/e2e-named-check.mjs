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

// Fails for a browser test file that no GitHub job runs: every dashboard/e2e/*.spec.ts must be
// named as `e2e/<file>` on a line of .github/workflows/ci.yml. A commented line does not count.
//
//   node scripts/e2e-named-check.mjs [repository folder]

import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = process.argv[2] ?? join(dirname(fileURLToPath(import.meta.url)), '..');
const workflow = readFileSync(join(root, '.github', 'workflows', 'ci.yml'), 'utf8');
const commands = workflow
  .split('\n')
  .filter((line) => !line.trimStart().startsWith('#'))
  .join('\n');
const specs = readdirSync(join(root, 'dashboard', 'e2e'))
  .filter((name) => name.endsWith('.spec.ts'));
const unnamed = specs.filter((name) => !commands.includes(`e2e/${name}`));

console.log(`Browser test files no job names: ${unnamed.length} of ${specs.length}`);

for (const name of unnamed) {
  console.log(`dashboard/e2e/${name}`);
}

if (specs.length === 0 || unnamed.length > 0) {
  process.exitCode = 1;
}
