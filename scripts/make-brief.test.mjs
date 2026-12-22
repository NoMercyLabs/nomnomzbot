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

// Tests for make-brief.mjs on a small fixture plan:  node --test scripts/make-brief.test.mjs

import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { before, describe, it } from 'node:test';
import { fileURLToPath } from 'node:url';

import { buildBrief, checkBundle, loadPlan, resolveRow } from './make-brief.mjs';

const script = join(dirname(fileURLToPath(import.meta.url)), 'make-brief.mjs');

const PLAN = `# Plan

## The packages

### Packages of step 1

#### Step 1, lane "page"

- **WP-A-01** Show unknown, not zero. Size S. Needs: none. Done when: a test shows "unknown". Rows: L7 **S-UNKNOWN**, UI-04a. Files: dashboard/src/views/a/A.vue, dashboard/src/views/a/aFacts.ts (new).
- **WP-A-02** Keep typed text (proof on the schedule). Size M, contract. Needs: WP-A-01. Done when: typed text stays. Rows: X-03, B-board/r3-s-thing-24. Files: dashboard/src/composables/useForm.ts (its rule, shared), dashboard/src/views/a/B.vue.
- **WP-A-03** Another medium one. Size M. Needs: none. Done when: ok. Rows: C-06. Files: dashboard/src/views/a/C.vue.
- **WP-A-04** A big one. Size L. Needs: none. Done when: big. Rows: PE-03. Files: dashboard/src/views/a/D.vue.

#### Step 1, lane "server"

- **WP-S-01** Trim nothing. Size S, migration. Needs: none. Done when: a test fails before the fix. Rows: PIPE-01, ENG-01, OVR-02. Files: server/src/NomNomzBot.Api/Hubs/Payloads.cs, server/src/NomNomzBot.Infrastructure/Tts, server/tests.
- **WP-S-02** Mixed. Size S. Needs: none. Done when: both. Rows: L7. Files: server/src/NomNomzBot.Api/X.cs, dashboard/src/views/s/S.vue.
- **WP-S-03** Docs only. Size S. Needs: none. Done when: text. Rows: L7. Files: .claude/docs/design/spec/moderation.md.
- **WP-S-04** Bad row. Size S. Needs: none. Done when: x. Rows: L9999. Files: scripts/x.mjs.
`;

const FILES = {
  'plan-2026-12-19/rows.md': [
    '# Old plan',
    '',
    '- **S-X** (a) line three',
    '- **S-Y** (b) line four',
    '- **S-Z** (c) line five',
    '- **S-W** (d) line six',
    '- **S-UNKNOWN** (O1) unknown values read as zero (`A.vue:111`)',
    '- **S-V** (e) line eight',
  ].join('\n'),
  'plan-2026-12-19/rows-status.md': [
    '# Status',
    '',
    '- L6 | S-OTHER | OPEN | Not this one | people | B.vue | - | S | B.vue:1',
    '- L7 | S-UNKNOWN | OPEN | Growth takeaway still uses ?? 0. | people | A.vue | - | S | A.vue:109-111',
  ].join('\n'),
  'plan-2026-12-19/extra-findings.md': [
    '# Open work',
    '',
    '- **X-03 Save the plan where it cannot be lost**',
    '  - The plan is only in an ignored worktree file.',
    '',
    '- **C-06 Automatic bans.** Owner said hate raids may auto-ban.',
    '',
    '- `board/r3-s-thing-24` (abc123): tests only. Not in master. Land it.',
    '- `stash@{0}`: 52 files, on an old commit.',
  ].join('\n'),
  'plan-2026-12-19/ui-inventory.md': [
    '### UI-03. Something else',
    '',
    '- What happens: other.',
    '',
    '### UI-04. Fresh server data overwrites what the user types',
    '',
    '- What happens: the typed text disappears.',
    '- Shared fix: use the take-over rule.',
    '',
    '### UI-05. Next',
  ].join('\n'),
  'plan-2026-12-19/pipeline-findings.md': '**PIPE-01** [High] You cannot write a check.\n- By hand it cannot be done.\n',
  'plan-2026-12-19/pipeline-engine-findings.md': '**ENG-01. The save check refuses real values.**\nDetail line.\n',
  'plan-2026-12-19/overlay-findings.md': "### OVR-02 [High] Another streamer sees Stoney's scenes\n\nBody text.\n\n### OVR-03 next\n",
  'spec/pipeline-editor.md': '# Spec\n\n### PE-02 Steps\n\nBody\n\n### PE-03 Write a check without code\n\nSECRET-SPEC-BODY\n',
};

let docs;
let planFile;

before(() => {
  docs = mkdtempSync(join(tmpdir(), 'make-brief-'));
  for (const [name, text] of Object.entries(FILES)) {
    const target = join(docs, name);
    mkdirSync(dirname(target), { recursive: true });
    writeFileSync(target, text);
  }
  planFile = join(docs, 'PLAN.md');
  writeFileSync(planFile, PLAN);
});

const plan = () => loadPlan(readFileSync(planFile, 'utf8'));
const pick = (...ids) => ids.map((id) => plan().get(id));

describe('parsing', () => {
  it('reads every field of a package line', () => {
    const pkg = plan().get('WP-A-02');
    assert.equal(pkg.size, 'M');
    assert.deepEqual(pkg.flags, ['contract']);
    assert.deepEqual(pkg.needs, ['WP-A-01']);
    assert.equal(pkg.done, 'typed text stays');
    assert.deepEqual(pkg.rows, ['X-03', 'B-board/r3-s-thing-24']);
    assert.deepEqual(pkg.files, ['dashboard/src/composables/useForm.ts', 'dashboard/src/views/a/B.vue']);
    assert.equal(pkg.lane, 'Step 1, lane "page"');
  });

  it('takes row tokens before the name and drops (new) from files', () => {
    const pkg = plan().get('WP-A-01');
    assert.deepEqual(pkg.rows, ['L7', 'UI-04a']);
    assert.deepEqual(pkg.files, ['dashboard/src/views/a/A.vue', 'dashboard/src/views/a/aFacts.ts']);
  });

  it('keeps the lane of each package and a migration flag', () => {
    assert.equal(plan().get('WP-S-01').lane, 'Step 1, lane "server"');
    assert.deepEqual(plan().get('WP-S-01').flags, ['migration']);
    assert.equal(plan().size, 8);
  });

  it('reads a follow-up package whose id ends in a small letter', () => {
    const text = [
      '## The packages',
      '#### Step 2, lane "speech"',
      '- **WP-XTR-04b** Fill the saved games. Size S. Needs: none. Done when: no game is empty. Rows: none. Files: server/A.cs.',
    ].join('\n');
    assert.deepEqual(loadPlan(`\n${text}`).get('WP-XTR-04b')?.files, ['server/A.cs']);
  });
});

describe('row resolving', () => {
  it('gives the old row and its status for an L row, status wins', () => {
    const hit = resolveRow('L7', docs);
    assert.match(hit.text, /unknown values read as zero/);
    assert.match(hit.text, /Status \(wins\): .*Growth takeaway still uses \?\? 0/);
    assert.match(hit.where, /rows\.md:7/);
  });

  it('strips the part letter of an L row', () => {
    assert.match(resolveRow('L7a', docs).text, /unknown values read as zero/);
  });

  it('finds an old row by its S- name, with its status', () => {
    const hit = resolveRow('S-UNKNOWN', docs);
    assert.match(hit.where, /rows\.md:7/);
    assert.match(hit.text, /Status \(wins\): .*Growth takeaway/);
    assert.match(resolveRow('L7ab', docs).text, /unknown values read as zero/);
  });

  it('finds a B- alias for a thing that is not a branch', () => {
    assert.match(resolveRow('B-stash0', docs).text, /52 files/);
  });

  it('finds X, C and B ids in extra-findings', () => {
    assert.match(resolveRow('X-03', docs).text, /only in an ignored worktree file/);
    assert.match(resolveRow('C-06', docs).text, /hate raids may auto-ban/);
    assert.match(resolveRow('B-board/r3-s-thing-24', docs).text, /tests only/);
  });

  it('finds a UI entry by its base id and stops at the next heading', () => {
    const hit = resolveRow('UI-04a', docs);
    assert.match(hit.text, /typed text disappears/);
    assert.doesNotMatch(hit.text, /UI-05/);
    assert.doesNotMatch(hit.text, /other\./);
  });

  it('finds PIPE, ENG and OVR findings', () => {
    assert.match(resolveRow('PIPE-01', docs).text, /cannot write a check/);
    assert.match(resolveRow('ENG-01', docs).text, /refuses real values/);
    const ovr = resolveRow('OVR-02', docs);
    assert.match(ovr.text, /Another streamer/);
    assert.doesNotMatch(ovr.text, /OVR-03/);
  });

  it('gives only the path and heading line for a spec id, never the body', () => {
    const hit = resolveRow('PE-03', docs);
    assert.match(hit.where, /spec[\\/]pipeline-editor\.md:7/);
    assert.match(hit.text, /PE-03 Write a check without code/);
    assert.doesNotMatch(hit.text, /SECRET-SPEC-BODY/);
  });

  it('throws on a row it cannot find', () => {
    assert.throws(() => resolveRow('L9999', docs), /L9999/);
    assert.throws(() => resolveRow('X-77', docs), /X-77/);
  });
});

describe('refusals', () => {
  it('accepts one package, a bundle of two, and a bundle of three small ones', () => {
    assert.doesNotThrow(() => checkBundle(pick('WP-A-01')));
    assert.doesNotThrow(() => checkBundle(pick('WP-A-01', 'WP-A-02')));
    const small = { ...plan().get('WP-A-01'), id: 'WP-A-06' };
    assert.doesNotThrow(() => checkBundle([...pick('WP-A-01', 'WP-A-02'), small]));
  });

  it('refuses more than 3 packages', () => {
    assert.throws(() => checkBundle(pick('WP-A-01', 'WP-A-02', 'WP-A-03', 'WP-A-04')), /more than 3/);
  });

  it('refuses more than 2 of size M', () => {
    const three = [...pick('WP-A-02', 'WP-A-03'), { ...plan().get('WP-A-02'), id: 'WP-A-05' }];
    assert.throws(() => checkBundle(three), /more than 2 of size M/);
  });

  it('refuses a size L together with another package', () => {
    assert.throws(() => checkBundle(pick('WP-A-04', 'WP-A-01')), /size L/);
    assert.doesNotThrow(() => checkBundle(pick('WP-A-04')));
  });

  it('refuses packages from different lanes', () => {
    assert.throws(() => checkBundle(pick('WP-A-01', 'WP-S-01')), /different lanes/);
  });
});

describe('the brief', () => {
  const opts = { worktree: 'C:/Projects/.work/worktrees/lane-a', model: 'sonnet', docsDir: undefined };
  const make = (ids, extra = {}) => buildBrief({ ...opts, docsDir: docs, packages: pick(...ids), ...extra });

  it('starts from the skeleton and names the files and the sources', () => {
    const brief = make(['WP-A-01']);
    assert.match(brief, /^You are one builder worker\. Model: sonnet\./);
    assert.match(brief, /Work in: C:\/Projects\/\.work\/worktrees\/lane-a\./);
    assert.match(brief, /Files you own: dashboard\/src\/views\/a\/A\.vue, dashboard\/src\/views\/a\/aFacts\.ts\./);
    assert.match(brief, /Do not push\./);
    assert.match(brief, /Rules applied:/);
    assert.match(brief, /unknown values read as zero/);
    assert.match(brief, /typed text disappears/);
    assert.match(brief, /Done when: a test shows "unknown"/);
    assert.ok(brief.indexOf('failing test') < brief.indexOf('Gates before you commit'));
  });

  it('picks the dashboard gate and the UI and TypeScript lines for page files', () => {
    const brief = make(['WP-A-01']);
    assert.match(brief, /scripts\/dashboard-commit\.ps1 -Paths dashboard\/src\/views\/a\/A\.vue,dashboard\/src\/views\/a\/aFacts\.ts/);
    assert.doesNotMatch(brief, /slice-check\.ps1/);
    assert.match(brief, /load the `sleak` skill before writing the screen/);
    assert.match(brief, /one primary action per group/);
    assert.match(brief, /as const satisfies/);
    assert.doesNotMatch(brief, /never `var`/);
  });

  it('picks the slice-check gate and the no-var line for server files', () => {
    const brief = make(['WP-S-01']);
    assert.match(brief, /scripts\/slice-check\.ps1 -TestProject tests\/NomNomzBot\.Api\.Tests/);
    assert.match(brief, /tests\/NomNomzBot\.Infrastructure\.Tests/);
    assert.match(brief, /Explicit types, never `var`/);
    assert.match(brief, /license header/);
    assert.doesNotMatch(brief, /dashboard-commit\.ps1/);
    assert.doesNotMatch(brief, /sleak/);
    assert.match(brief, /both migration sets/);
  });

  it('gives both gates for a package that touches both halves', () => {
    const brief = make(['WP-S-02']);
    assert.match(brief, /slice-check\.ps1/);
    assert.match(brief, /dashboard-commit\.ps1/);
  });

  it('gives no heavy gate for a documents-only package', () => {
    const brief = make(['WP-S-03']);
    assert.doesNotMatch(brief, /slice-check\.ps1|dashboard-commit\.ps1/);
    assert.match(brief, /own test file/);
  });

  it('names the generated files of a contract package', () => {
    const brief = make(['WP-A-02']);
    assert.match(brief, /server\/openapi\/v1\.json/);
    assert.match(brief, /dashboard\/src\/api\/schema\.d\.ts/);
  });

  it('points to the spec for a PE row without pasting it', () => {
    const brief = make(['WP-A-04']);
    assert.match(brief, /spec[\\/]pipeline-editor\.md:7/);
    assert.doesNotMatch(brief, /SECRET-SPEC-BODY/);
  });

  it('carries the facts file when given', () => {
    assert.match(make(['WP-A-01'], { facts: 'C:/facts/lane-a.md' }), /Facts file: C:\/facts\/lane-a\.md/);
  });

  it('lists every package of a bundle with its own done-when', () => {
    const brief = make(['WP-A-01', 'WP-A-02']);
    assert.match(brief, /WP-A-01.*Show unknown/);
    assert.match(brief, /WP-A-02.*Keep typed text/);
    assert.match(brief, /Done when: typed text stays/);
  });

  it('refuses an unknown model', () => {
    assert.throws(() => make(['WP-A-01'], { model: 'gpt' }), /model/);
  });
});

describe('command line', () => {
  const run = (...args) => spawnSync(process.execPath, [script, '--plan', planFile, ...args], { encoding: 'utf8' });

  it('writes the brief to --out and exits 0', () => {
    const out = join(docs, 'brief.md');
    const result = run('WP-A-01', '--worktree', 'C:/w/lane', '--model', 'sonnet', '--out', out);
    assert.equal(result.status, 0, result.stderr);
    assert.match(readFileSync(out, 'utf8'), /^You are one builder worker\./);
  });

  it('exits 1 and says why for an unknown id', () => {
    const result = run('WP-NOPE-1', '--worktree', 'C:/w/lane', '--model', 'sonnet');
    assert.equal(result.status, 1);
    assert.match(result.stderr, /unknown package WP-NOPE-1/);
  });

  it('exits 1 for a package listed twice', () => {
    const result = run('WP-A-01', 'WP-A-01', '--worktree', 'C:/w/lane', '--model', 'sonnet');
    assert.equal(result.status, 1);
    assert.match(result.stderr, /WP-A-01 is listed twice/);
  });

  it('exits 1 for a row that cannot be resolved', () => {
    const result = run('WP-S-04', '--worktree', 'C:/w/lane', '--model', 'sonnet');
    assert.equal(result.status, 1);
    assert.match(result.stderr, /L9999/);
  });

  it('exits 2 without a worktree', () => {
    assert.equal(run('WP-A-01', '--model', 'sonnet').status, 2);
  });
});
