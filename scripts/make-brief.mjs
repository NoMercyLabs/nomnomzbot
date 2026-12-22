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

// Writes a builder brief from the execution plan, so nobody writes one by hand.
//
//   node scripts/make-brief.mjs WP-UI-01 [WP-UI-04] --worktree <path> --model <haiku|sonnet|opus>
//        [--facts <file>] [--out <file>] [--plan <file>]
//
// It reads each package line under "The packages", resolves every Rows token to its source text as the
// top of the plan explains, and fills the skeleton of .claude/skills/dispatch-a-builder/SKILL.md. Check
// the result with: sh scripts/brief-check.sh <brief> --type general-purpose --model <model>
// Exit 0 = brief written; exit 1 = the bundle or a row is refused; exit 2 = a usage error.

import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const MODELS = ['haiku', 'sonnet', 'opus'];
const MAX_PACKAGES = 3;
const MAX_MEDIUM = 2;
const MAX_ENTRY_CHARS = 800;
const MINUTES_BY_SIZE = { S: 15, M: 25, L: 35 };
// A time budget of 40 minutes or more needs an "Executor" line in the brief, so a builder stays below it.
const MAX_MINUTES = 35;

const ENTRY_FILES = [
  [/^[XC]-\d+/, 'plan-2026-12-19/extra-findings.md'],
  [/^UI-/, 'plan-2026-12-19/ui-inventory.md'],
  [/^PIPE-/, 'plan-2026-12-19/pipeline-findings.md'],
  [/^ENG-/, 'plan-2026-12-19/pipeline-engine-findings.md'],
  [/^OVR-/, 'plan-2026-12-19/overlay-findings.md'],
];
const SPEC_FILES = [
  [/^PE-/, 'spec/pipeline-editor.md'],
  [/^OE-/, 'spec/overlay-editor.md'],
];

// B- ids that are not a branch name: the text they stand for in extra-findings.md.
const BOARD_ALIASES = { stash0: 'stash@{0}', 'merged-branches': 'Already in master, safe to delete' };

export class UsageError extends Error {}
export class RefusalError extends Error {}

const escapeRegex = (text) => text.replace(/[.*+?^${}()|[\]\\/]/g, '\\$&');

const readLines = (docsDir, relativePath) => readFileSync(join(docsDir, relativePath), 'utf8').split(/\r?\n/);

function splitOutsideParentheses(text) {
  const parts = [];
  let depth = 0;
  let current = '';
  for (const character of text) {
    if (character === '(') depth++;
    if (character === ')') depth--;
    if (character === ',' && depth === 0) {
      parts.push(current.trim());
      current = '';
      continue;
    }
    current += character;
  }
  parts.push(current.trim());
  return parts.filter((part) => part.length > 0);
}

function sliceFields(tail) {
  const markers = ['Needs: ', 'Done when: ', 'Rows: ', 'Files: '];
  const fields = {};
  let from = 0;
  const found = markers.map((marker) => {
    const at = tail.indexOf(marker, from);
    if (at < 0) throw new RefusalError(`package line has no "${marker.trim()}"`);
    from = at + marker.length;
    return { marker, at };
  });
  found.forEach((entry, index) => {
    const end = index + 1 < found.length ? found[index + 1].at : tail.length;
    const value = tail.slice(entry.at + entry.marker.length, end).trim();
    fields[entry.marker.trim().slice(0, -1)] = value.replace(/\.$/, '');
  });
  return fields;
}

function parsePackageLine(id, body, lane) {
  const sizeMatch = /\sSize ([SML])((?:, [a-z]+)*)\./.exec(body);
  if (!sizeMatch) throw new RefusalError(`${id} has no "Size S|M|L" in its line`);
  const fields = sliceFields(body.slice(sizeMatch.index + sizeMatch[0].length));
  return {
    id,
    lane,
    title: body.slice(0, sizeMatch.index).trim(),
    size: sizeMatch[1],
    flags: sizeMatch[2].split(', ').filter((flag) => flag.length > 0),
    needs: fields.Needs === 'none' ? [] : splitOutsideParentheses(fields.Needs),
    done: fields['Done when'],
    rows: splitOutsideParentheses(fields.Rows).map((row) => row.split(' ')[0]),
    files: splitOutsideParentheses(fields.Files).map((file) => file.replace(/\s*\(.*\)$/, '')),
  };
}

export function loadPlan(planText) {
  const packages = new Map();
  const start = planText.indexOf('\n## The packages');
  let lane = '';
  for (const line of planText.slice(start < 0 ? 0 : start).split(/\r?\n/)) {
    const heading = /^#### (.+)$/.exec(line);
    if (heading) lane = heading[1];
    const entry = /^- \*\*([A-Z]+-[A-Z0-9-]+[a-z]?)\*\* (.+)$/.exec(line);
    if (entry && lane) packages.set(entry[1], parsePackageLine(entry[1], entry[2], lane));
  }
  return packages;
}

export function selectPackages(plan, ids) {
  const seen = new Set();
  return ids.map((id) => {
    if (!plan.has(id)) throw new RefusalError(`unknown package ${id}`);
    if (seen.has(id)) throw new RefusalError(`${id} is listed twice`);
    seen.add(id);
    return plan.get(id);
  });
}

export function checkBundle(packages) {
  if (packages.length > MAX_PACKAGES) {
    throw new RefusalError(`more than ${MAX_PACKAGES} packages in one brief`);
  }
  if (packages.filter((pkg) => pkg.size === 'M').length > MAX_MEDIUM) {
    throw new RefusalError(`more than ${MAX_MEDIUM} of size M in one brief`);
  }
  if (packages.length > 1 && packages.some((pkg) => pkg.size === 'L')) {
    throw new RefusalError('a size L package gets its own brief, with no other package');
  }
  if (new Set(packages.map((pkg) => pkg.lane)).size > 1) {
    throw new RefusalError('packages from different lanes cannot share a brief');
  }
}

function entryEnd(lines, start) {
  const heading = /^(#{1,6}) /.exec(lines[start]);
  for (let index = start + 1; index < lines.length; index++) {
    const line = lines[index];
    const nextHeading = /^(#{1,6}) /.exec(line);
    if (heading && nextHeading && nextHeading[1].length <= heading[1].length) return index;
    if (heading) continue;
    if (line.trim() === '' || nextHeading || /^(- )?\*\*/.test(line)) return index;
  }
  return lines.length;
}

const shorten = (text, limit) => (text.length > limit ? `${text.slice(0, limit)} ...` : text);

function oneLine(lines, start, end) {
  const text = lines.slice(start, end).map((line) => line.trim()).filter(Boolean).join(' / ');
  return shorten(text, MAX_ENTRY_CHARS);
}

function findEntry(lines, token) {
  const candidates = [token, token.replace(/[a-z]$/, '')];
  for (const id of candidates) {
    const pattern = new RegExp(`^(?:#{1,4} |- )?\\*{0,2}${escapeRegex(id)}(?![A-Za-z0-9-])`);
    const start = lines.findIndex((line) => pattern.test(line));
    if (start >= 0) return start;
  }
  return -1;
}

function resolveOldRow(token, docsDir) {
  const rows = readLines(docsDir, 'plan-2026-12-19/rows.md');
  const lineNumber = token.startsWith('L')
    ? Number(/^L(\d+)/.exec(token)[1])
    : rows.findIndex((line) => line.startsWith(`- **${token}**`)) + 1;
  if (lineNumber < 1 || lineNumber > rows.length || rows[lineNumber - 1].trim() === '') {
    throw new RefusalError(`row ${token}: rows.md has no text for it`);
  }
  const statusLine = readLines(docsDir, 'plan-2026-12-19/rows-status.md').find((line) =>
    line.startsWith(`- L${lineNumber} |`),
  );
  const status = statusLine ?? 'no status line in rows-status.md';
  return {
    where: `plan-2026-12-19/rows.md:${lineNumber}`,
    text: `${shorten(rows[lineNumber - 1].trim(), MAX_ENTRY_CHARS)} Status (wins): ${shorten(status, MAX_ENTRY_CHARS)}`,
  };
}

function resolveBoardBranch(token, docsDir) {
  const branch = BOARD_ALIASES[token.slice(2)] ?? token.slice(2);
  const lines = readLines(docsDir, 'plan-2026-12-19/extra-findings.md');
  const start = lines.findIndex((line) => line.includes(branch));
  if (start < 0) throw new RefusalError(`row ${token} not found in extra-findings.md`);
  return { where: `plan-2026-12-19/extra-findings.md:${start + 1}`, text: oneLine(lines, start, entryEnd(lines, start)) };
}

function resolveFromList(token, docsDir, files, headingOnly) {
  const file = files.find(([pattern]) => pattern.test(token))?.[1];
  if (!file) return undefined;
  const lines = readLines(docsDir, file);
  const start = findEntry(lines, token);
  if (start < 0) throw new RefusalError(`row ${token} not found in ${file}`);
  const end = headingOnly ? start + 1 : entryEnd(lines, start);
  return { where: `${file}:${start + 1}`, text: oneLine(lines, start, end) };
}

export function resolveRow(token, docsDir) {
  if (/^L\d+[a-z]*$/.test(token) || /^S-/.test(token)) return resolveOldRow(token, docsDir);
  if (token.startsWith('B-')) return resolveBoardBranch(token, docsDir);
  const hit =
    resolveFromList(token, docsDir, SPEC_FILES, true) ?? resolveFromList(token, docsDir, ENTRY_FILES, false);
  if (!hit) throw new RefusalError(`row ${token}: no source file knows this kind of id`);
  return hit;
}

const isServer = (file) => file.startsWith('server/');
const isDashboard = (file) => file.startsWith('dashboard/');

function testProjectOf(file) {
  const layer = /^server\/src\/NomNomzBot\.(\w+)/.exec(file)?.[1];
  const direct = /^server\/tests\/(NomNomzBot\.\w+\.Tests)/.exec(file)?.[1];
  if (direct) return `tests/${direct}`;
  return layer ? `tests/NomNomzBot.${layer}.Tests` : 'tests/<the project that holds your own tests>';
}

function gateLines(files) {
  const lines = [];
  const serverFiles = files.filter(isServer);
  const byProject = Map.groupBy(serverFiles, testProjectOf);
  for (const [project, projectFiles] of byProject) {
    lines.push(
      `scripts/slice-check.ps1 -TestProject ${project} -Filter "FullyQualifiedName~<your own test classes>" -Paths ${projectFiles.join(',')}`,
    );
  }
  const dashboardFiles = files.filter(isDashboard);
  if (dashboardFiles.length > 0) lines.push(`scripts/dashboard-commit.ps1 -Paths ${dashboardFiles.join(',')}`);
  return lines;
}

function styleLines(packages, files) {
  const lines = [];
  const flags = new Set(packages.flatMap((pkg) => pkg.flags));
  if (files.some(isServer)) {
    lines.push(
      'Explicit types, never `var` (`.editorconfig` IDE0008 is an error). Every new source file starts with the license header of this repo, copied from a neighbour.',
    );
  }
  if (files.some(isDashboard)) {
    lines.push(
      'TypeScript and Vue: no annotation the value already has, constant tables `as const satisfies`, and `eslint --fix` on your files before the gate.',
    );
    lines.push('Every new word goes in `dashboard/src/i18n/schema/en.json` and `nl.json`.');
  }
  if (files.some((file) => file.endsWith('.vue'))) {
    lines.push(
      'You must load the `sleak` skill before writing the screen. The work is judged on three rules: one primary action per group, concentric radius, scarce accent.',
    );
  }
  if (flags.has('contract')) {
    lines.push(
      'Contract change: the train makes `server/openapi/v1.json` and `dashboard/src/api/schema.d.ts` again from the code. Never edit them by hand.',
    );
  }
  if (flags.has('migration')) {
    lines.push(
      'Schema change: write both migration sets (Postgres under `Infrastructure/Platform/Persistence/Migrations`, SQLite in `NomNomzBot.Migrations.Sqlite`). Never merge an AppDbContext snapshot by hand.',
    );
  }
  return lines;
}

function packageLines(pkg) {
  const needs = pkg.needs.length > 0 ? ` Needs on master first: ${pkg.needs.join(', ')}.` : '';
  return [`- ${pkg.id} (size ${pkg.size}): ${pkg.title} Done when: ${pkg.done}.${needs}`];
}

function sourceLines(packages, docsDir) {
  const tokens = [...new Set(packages.flatMap((pkg) => pkg.rows))].filter((token) => token !== 'none');
  return tokens.map((token) => {
    const hit = resolveRow(token, docsDir);
    return `- ${token} (${hit.where}): ${hit.text}`;
  });
}

export function buildBrief({ packages, worktree, model, docsDir, facts }) {
  if (!MODELS.includes(model)) throw new UsageError(`model must be one of ${MODELS.join(', ')}`);
  checkBundle(packages);
  const files = [...new Set(packages.flatMap((pkg) => pkg.files))];
  const gates = gateLines(files);
  const minutes = Math.min(MAX_MINUTES, packages.reduce((sum, pkg) => sum + MINUTES_BY_SIZE[pkg.size], 0));
  const ids = packages.map((pkg) => pkg.id).join(' and ');
  return [
    `You are one builder worker. Model: ${model}.`,
    `Task (one item): ${packages.length > 1 ? `the bundle ${ids}, built in this order` : `${ids}: ${packages[0].title}`}`,
    `Work in: ${worktree}. Files you own: ${files.join(', ')}. Touch nothing else.`,
    'Packages:',
    ...packages.flatMap(packageLines),
    'Sources of the rows. The status text wins over the old row text:',
    ...sourceLines(packages, docsDir),
    ...(facts ? [`Facts file: ${facts}. It names the exact files and lines. Do not re-research.`] : []),
    'Reuse: the neighbour files of your own files and a `grep -n` of the repo -> extend what exists; a new block only where nothing fits.',
    '- Write the failing test, run it, save the failing output. Read at most ~40k tokens before the first test file; find a symbol with `grep -n` and read only that range.',
    '- Make every Done-when line true, one package at a time. The test asserts state changes, emitted events and side effects, never "returned non-null".',
    ...styleLines(packages, files).map((line) => `- ${line}`),
    '- Run only your own tests. Format, the unused-usings check and the inspection run once per train, not here.',
    gates.length > 0
      ? `Gates before you commit: ${gates.join(' ; ')}. Heavy runs go through C:/Projects/NoMercy/.claude/scripts/heavy-run.ps1 -Name <name> -WorkDir ${worktree} -Command "<the gate>"; wait for its done.txt; one heavy run at a time on the machine. Commit by explicit pathspec. Do not push. Never bypass a hook.`
      : 'Gates before you commit: run your own test file and nothing else. Commit by explicit pathspec. Do not push. Never bypass a hook.',
    `Time budget: ${minutes} minutes.`,
    'Context budget 150k: at 100k, write or update a handoff file in the session scratchpad and report its path.',
    'Report: one sentence; details go to a file.',
    '',
    'Rules applied:',
    '- tests-first: the failing test is written and run before any production edit.',
    '- one-lane-one-builder: this brief holds only packages of one lane, with disjoint files.',
    '- no-push: the train pushes, never the builder.',
    '',
  ].join('\n');
}

function parseArguments(argv) {
  const options = {};
  const ids = [];
  for (let index = 0; index < argv.length; index++) {
    const argument = argv[index];
    if (!argument.startsWith('--')) {
      ids.push(argument);
      continue;
    }
    options[argument.slice(2)] = argv[++index];
  }
  return { ids, options };
}

function main(argv) {
  const { ids, options } = parseArguments(argv);
  if (ids.length === 0 || !options.worktree || !options.model) {
    throw new UsageError('usage: make-brief.mjs <WP-id> [<WP-id>...] --worktree <path> --model <haiku|sonnet|opus> [--facts <file>] [--out <file>]');
  }
  if (options.facts && !existsSync(options.facts)) throw new UsageError(`facts file not found: ${options.facts}`);
  const scriptDirectory = dirname(fileURLToPath(import.meta.url));
  const planFile = options.plan ?? join(scriptDirectory, '..', '.claude/docs/design/SHORTCOMINGS-EXECUTION-PLAN.md');
  const plan = loadPlan(readFileSync(planFile, 'utf8'));
  const brief = buildBrief({
    packages: selectPackages(plan, ids),
    worktree: options.worktree,
    model: options.model,
    docsDir: dirname(planFile),
    facts: options.facts,
  });
  if (options.out) writeFileSync(options.out, brief);
  else process.stdout.write(brief);
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  try {
    main(process.argv.slice(2));
  } catch (error) {
    if (!(error instanceof UsageError || error instanceof RefusalError)) throw error;
    process.stderr.write(`make-brief: ${error.message}\n`);
    process.exit(error instanceof UsageError ? 2 : 1);
  }
}
