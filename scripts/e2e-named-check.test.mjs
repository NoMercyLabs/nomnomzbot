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

// Tests for e2e-named-check.mjs on a small made-up repository:
//   node --test scripts/e2e-named-check.test.mjs

import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { after, describe, it } from 'node:test';
import { fileURLToPath } from 'node:url';

const script = join(dirname(fileURLToPath(import.meta.url)), 'e2e-named-check.mjs');
const made = [];

function check(specs, workflow) {
  const root = mkdtempSync(join(tmpdir(), 'e2e-named-'));

  made.push(root);
  mkdirSync(join(root, 'dashboard', 'e2e'), { recursive: true });
  mkdirSync(join(root, '.github', 'workflows'), { recursive: true });
  writeFileSync(join(root, '.github', 'workflows', 'ci.yml'), workflow);

  for (const name of specs) {
    writeFileSync(join(root, 'dashboard', 'e2e', name), '');
  }

  return spawnSync(process.execPath, [script, root], { encoding: 'utf8' });
}

describe('e2e-named-check', () => {
  after(() => {
    for (const root of made) {
      rmSync(root, { recursive: true, force: true });
    }
  });

  it('passes when a job names every browser test file', () => {
    const run = check(
      ['chat.spec.ts', 'board.spec.ts', 'warm-up.ts'],
      'run: npx playwright test e2e/chat.spec.ts e2e/board.spec.ts\n',
    );

    assert.equal(run.stdout, 'Browser test files no job names: 0 of 2\n');
    assert.equal(run.status, 0);
  });

  it('fails and names the file that no job runs', () => {
    const run = check(
      ['chat.spec.ts', 'board.spec.ts'],
      'run: npx playwright test e2e/chat.spec.ts\n',
    );

    assert.equal(
      run.stdout,
      'Browser test files no job names: 1 of 2\ndashboard/e2e/board.spec.ts\n',
    );
    assert.equal(run.status, 1);
  });

  it('does not count a file that only a comment names', () => {
    const run = check(['board.spec.ts'], '  # run: npx playwright test e2e/board.spec.ts\n');

    assert.equal(run.status, 1);
  });

  it('fails when it finds no browser test file at all', () => {
    const run = check([], 'run: npx playwright test\n');

    assert.equal(run.status, 1);
  });
});
