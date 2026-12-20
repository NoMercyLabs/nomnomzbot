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

// plan-cost: the cost list of the execution plan, one JSON line per finished package.
// Usage:
//   node scripts/plan-cost.mjs add --package <id> --step <n> --tokens <n> --builder-runs <n> --ci-runs <n> --red-runs <n> [--note text]
//   node scripts/plan-cost.mjs report [--step n]
// The size (S, M or L) of a package is read from its line in the plan. --log and --plan name other files (tests).
import { appendFileSync, existsSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const designFolder = join(root, '.claude', 'docs', 'design');
const numberFields = ['step', 'tokens', 'builder-runs', 'ci-runs', 'red-runs'];

function parseArgs(argv) {
  const [command, ...rest] = argv;
  const options = {};
  for (let i = 0; i < rest.length; i += 2) options[rest[i].replace(/^--/, '')] = rest[i + 1];
  return { command, options };
}

function fail(message) {
  process.stderr.write(`plan-cost: ${message}\n`);
  process.exit(1);
}

function buildRow(options) {
  if (!options.package) fail('--package is required');
  const row = { package: options.package };
  for (const field of numberFields) {
    const value = Number(options[field]);
    if (options[field] === undefined || options[field] === '' || !Number.isFinite(value)) {
      fail(`--${field} must be a number`);
    }
    row[field.replace(/-(\w)/g, (_, letter) => letter.toUpperCase())] = value;
  }
  if (options.note) row.note = options.note;
  return row;
}

function readRows(logPath) {
  if (!existsSync(logPath)) return [];
  return readFileSync(logPath, 'utf8')
    .split('\n')
    .filter((line) => line.trim() !== '')
    .map((line) => JSON.parse(line));
}

function readSizes(planPath) {
  const sizes = new Map();
  if (!existsSync(planPath)) return sizes;
  for (const line of readFileSync(planPath, 'utf8').split('\n')) {
    const match = line.match(/^- \*\*([A-Z]+(?:-[A-Z]+)?-\d+)\*\*.*?\bSize ([SML])\b/);
    if (match) sizes.set(match[1], match[2]);
  }
  return sizes;
}

const sum = (rows, key) => rows.reduce((total, row) => total + row[key], 0);
const round = (value) => Math.round(value * 100) / 100;
const mean = (rows, key) => round(sum(rows, key) / rows.length);

function groupBy(rows, keyOf) {
  const groups = new Map();
  for (const row of rows) {
    const key = keyOf(row);
    groups.set(key, [...(groups.get(key) ?? []), row]);
  }
  return groups;
}

function meanLine(label, rows) {
  return `${label}: ${rows.length} rows, mean ${mean(rows, 'tokens')} tokens, ${mean(rows, 'builderRuns')} builder runs, ${mean(rows, 'ciRuns')} CI runs, ${mean(rows, 'redRuns')} red runs`;
}

function buildReport(rows, sizes) {
  if (rows.length === 0) return ['No cost rows yet.'];
  const lines = [
    `Total: ${rows.length} rows, ${sum(rows, 'tokens')} tokens, ${sum(rows, 'builderRuns')} builder runs, ${sum(rows, 'ciRuns')} CI runs, ${sum(rows, 'redRuns')} red runs`,
  ];
  for (const [id, group] of groupBy(rows, (row) => row.package)) lines.push(meanLine(`Package ${id}`, group));
  const bySize = groupBy(rows, (row) => sizes.get(row.package) ?? 'unknown');
  for (const [size, group] of [...bySize].sort(([a], [b]) => a.localeCompare(b))) {
    lines.push(meanLine(`Size ${size}`, group));
  }
  return lines;
}

const { command, options } = parseArgs(process.argv.slice(2));
const logPath = options.log ?? join(designFolder, 'plan-cost.jsonl');
const planPath = options.plan ?? join(designFolder, 'SHORTCOMINGS-EXECUTION-PLAN.md');

if (command === 'add') {
  appendFileSync(logPath, `${JSON.stringify(buildRow(options))}\n`);
} else if (command === 'report') {
  const rows = readRows(logPath).filter((row) => options.step === undefined || row.step === Number(options.step));
  process.stdout.write(`${buildReport(rows, readSizes(planPath)).join('\n')}\n`);
} else {
  fail('usage: plan-cost.mjs add --package <id> --step <n> --tokens <n> --builder-runs <n> --ci-runs <n> --red-runs <n> [--note text] | report [--step n]');
}
