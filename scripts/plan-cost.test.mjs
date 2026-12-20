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

// Tests for plan-cost.mjs. Run: node --test scripts/plan-cost.test.mjs
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';

const script = fileURLToPath(new URL('./plan-cost.mjs', import.meta.url));

function makeFixture() {
  const dir = mkdtempSync(join(tmpdir(), 'plan-cost-'));
  const log = join(dir, 'cost.jsonl');
  const plan = join(dir, 'plan.md');
  writeFileSync(
    plan,
    '- **WP-UI-71** Home. Size L. Needs: none.\n- **WP-UI-72** Events. Size M. Needs: none.\n- **PE-03** Step. Size M. Needs: none.\n',
  );
  return { log, plan };
}

function run(args, fixture) {
  return spawnSync('node', [script, ...args, '--log', fixture.log, '--plan', fixture.plan], {
    encoding: 'utf8',
  });
}

function addRow(fixture, id, step, tokens, builderRuns, ciRuns, redRuns, extra = []) {
  return run(
    ['add', '--package', id, '--step', step, '--tokens', tokens, '--builder-runs', builderRuns,
      '--ci-runs', ciRuns, '--red-runs', redRuns, ...extra],
    fixture,
  );
}

test('add appends one JSON line with numbers as numbers', () => {
  const fixture = makeFixture();
  const result = addRow(fixture, 'WP-UI-72', '1', '1000', '2', '1', '0', ['--note', 'first try']);
  assert.equal(result.status, 0, result.stderr);
  const lines = readFileSync(fixture.log, 'utf8').trim().split('\n');
  assert.equal(lines.length, 1);
  assert.deepEqual(JSON.parse(lines[0]), {
    package: 'WP-UI-72',
    step: 1,
    tokens: 1000,
    builderRuns: 2,
    ciRuns: 1,
    redRuns: 0,
    note: 'first try',
  });
});

test('add refuses a missing or non-numeric field and writes nothing', () => {
  const fixture = makeFixture();
  const result = addRow(fixture, 'WP-UI-72', '1', 'many', '2', '1', '0');
  assert.notEqual(result.status, 0);
  assert.match(result.stderr, /--tokens/);
  const missing = run(['add', '--package', 'WP-UI-72', '--step', '1'], fixture);
  assert.notEqual(missing.status, 0);
});

test('report prints totals, mean per package and mean per size as plain lines', () => {
  const fixture = makeFixture();
  addRow(fixture, 'WP-UI-72', '1', '1000', '2', '1', '0');
  addRow(fixture, 'WP-UI-72', '1', '3000', '1', '1', '1');
  addRow(fixture, 'PE-03', '2', '2000', '1', '0', '0');
  addRow(fixture, 'WP-UI-71', '2', '9000', '3', '2', '1');
  const result = run(['report'], fixture);
  assert.equal(result.status, 0, result.stderr);
  const out = result.stdout;
  assert.match(out, /Total: 4 rows, 15000 tokens, 7 builder runs, 4 CI runs, 2 red runs/);
  assert.match(out, /Package WP-UI-72: 2 rows, mean 2000 tokens, 1\.5 builder runs, 1 CI runs, 0\.5 red runs/);
  assert.match(out, /Size M: 3 rows, mean 2000 tokens/);
  assert.match(out, /Size L: 1 rows, mean 9000 tokens/);
  assert.doesNotMatch(out, /\|/);
});

test('report --step counts only that step', () => {
  const fixture = makeFixture();
  addRow(fixture, 'WP-UI-72', '1', '1000', '1', '1', '0');
  addRow(fixture, 'PE-03', '2', '2000', '1', '0', '0');
  const result = run(['report', '--step', '2'], fixture);
  assert.match(result.stdout, /Total: 1 rows, 2000 tokens/);
  assert.doesNotMatch(result.stdout, /WP-UI-72/);
});

test('report on an empty or missing list says so and exits 0', () => {
  const fixture = makeFixture();
  const result = run(['report'], fixture);
  assert.equal(result.status, 0);
  assert.match(result.stdout, /No cost rows yet/);
});

test('a package that the plan does not know is counted under size unknown', () => {
  const fixture = makeFixture();
  addRow(fixture, 'WP-ZZZ-01', '1', '500', '1', '1', '0');
  assert.match(run(['report'], fixture).stdout, /Size unknown: 1 rows, mean 500 tokens/);
});
