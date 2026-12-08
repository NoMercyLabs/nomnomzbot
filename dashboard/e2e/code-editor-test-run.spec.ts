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

// The code editor window's console and test run. Ported from the server editor's E2E tests (EditorConsoleTests,
// EditorTestRunPanelTests, EditorTestRunUnsavedCodeTests and the test-run cases of EditorBuildErrorMarkersTests);
// the fixture's fake test run stands in for the API and returns made-up results.
import { expect, test, type Page } from '@playwright/test';
import type { ConsoleEntry } from '@/components/code-editor/useEditorConsole';
import type { BuildError, EditorOutcome, TestRunResult, TestTrigger } from '@/composables/useEditorBridge';

const PAGE_URL = '/e2e/fixtures/code-editor-window.html';
const SOURCE = 'const a = 1;\nconst b = 2;\nconst c = 3;\nconst d = 4;\n';
const EDIT = '// unsaved edit';
const TIME = /^\d{1,2}:\d{2}:\d{2}/;

const CHEER_TRIGGER = {
  id: 'CheerEvent',
  label: 'channel.cheer (Kitte)',
  variables: {
    user: 'Kitte',
    'user.name': 'kitte',
    bits: '500',
    anonymous: 'false',
  },
} as const satisfies TestTrigger;

const COMMAND_TRIGGER = {
  id: 'command',
  label: 'command (Kitte)',
  variables: {
    user: 'Kitte',
    args: '',
    'args.count': '0',
  },
} as const satisfies TestTrigger;

const THREW = {
  message: 'boom',
  file: 'index.js',
  line: 3,
  column: 7,
} as const satisfies BuildError;

const LINE_TWO_BUILD_ERROR = {
  message: 'x',
  file: 'index.js',
  line: 2,
  column: 1,
} as const satisfies BuildError;

// The server editor's widget console calls (EditorConsoleTests), one of every level, on lines 4 to 9.
const LEVEL_ENTRIES = [
  {
    level: 'log',
    text: 'plain log',
    where: 'index.html:4',
  },
  {
    level: 'info',
    text: 'an info',
    where: 'index.html:5',
  },
  {
    level: 'warn',
    text: 'a warning',
    where: 'index.html:6',
  },
  {
    level: 'error',
    text: 'an error',
    where: 'index.html:7',
  },
  {
    level: 'debug',
    text: 'a debug',
    where: 'index.html:8',
  },
  {
    level: 'log',
    text: '{"user":"kitte","n":2}',
    where: 'index.html:9',
  },
] as const satisfies ConsoleEntry[];

test.use({ headless: true });
test.describe.configure({ timeout: 60_000 });

type RunMarker = {
  file: string;
  line: number;
  column: number;
  message: string;
};

function result(overrides: Partial<TestRunResult>): EditorOutcome<TestRunResult> {
  return {
    ok: true,
    value: {
      success: true,
      durationMs: 3,
      hostCallCount: 0,
      error: null,
      chatOutput: [],
      variablesSet: null,
      timeline: [],
      console: null,
      effects: [],
      ...overrides,
    },
  };
}

function consoleTimeline(lines: readonly string[]): TestRunResult['timeline'] {
  return lines.map((text, index) => ({
    seq: index + 1,
    kind: 'console',
    text,
  }));
}

async function openScript(page: Page, theme = 'dark'): Promise<void> {
  // These tests are about the run; code-editor-strict-rules.spec.ts covers the strict rules.
  await page.addInitScript(() => localStorage.setItem('nnz.editor.strictRules', 'false'));
  await page.goto(`${PAGE_URL}?theme=${theme}`);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((payload) => window.prepareWindow(payload), {
    title: 'Chat greeter',
    files: { 'index.js': SOURCE },
    entry: 'index.js',
    withTestRun: true,
    testTriggers: [CHEER_TRIGGER, COMMAND_TRIGGER],
  });

  await page.locator('#opener').click();
  await expect(page.locator('[data-editor-host] .view-line').first()).toBeVisible();
  await openTool(page, 'run');
}

async function pickEvent(page: Page, name: string): Promise<void> {
  await page.locator('[data-test-run-trigger]').click();
  await page.getByRole('option', { name }).click();
  await expect(page.locator('[data-test-run-trigger]')).toHaveText(name);
}

// Problems and Console share the bottom tool window place; a run brings Console up, the stripe icon either.
async function openTool(page: Page, id: 'problems' | 'console' | 'run'): Promise<void> {
  const icon = page.locator(`[data-tool-stripe] [data-tool="${id}"]`);

  if (await icon.getAttribute('aria-pressed') !== 'true') {
    await icon.click();
  }

  await expect(page.locator(`[data-tool-window="${id}"]`)).toBeVisible();
}

async function runTest(page: Page, next: EditorOutcome<TestRunResult>): Promise<void> {
  const before = await page.evaluate(() => window.testRuns.length);

  await page.evaluate((outcome) => {
    window.nextRun = outcome;
  }, next);

  await page.locator('[data-test-run-start]').click();
  await expect.poll(() => page.evaluate(() => window.testRuns.length)).toBe(before + 1);
  await expect(page.locator('[data-test-run-status]')).toBeVisible();
}

function markersOf(page: Page, owner: string): Promise<RunMarker[]> {
  return page.evaluate((name) => window.monaco.editor
    .getModelMarkers({ owner: name })
    .map((marker) => ({
      file: marker.resource.path.slice(1),
      line: marker.startLineNumber,
      column: marker.startColumn,
      message: marker.message,
    })), owner);
}

const runMarkers = (page: Page) => markersOf(page, 'nnz-test-run');
const buildMarkers = (page: Page) => markersOf(page, 'nnz-build');
const consoleRows = (page: Page) => page.locator('[data-console-row]');
const savedCount = (page: Page) => page.evaluate(() => window.savedFiles.length);

async function typeAnEdit(page: Page): Promise<void> {
  await page.locator('[data-editor-host] .view-line').first().click();
  await page.keyboard.press('End');
  await page.keyboard.type(EDIT);
  await expect(page.locator('[data-editor-host] .view-lines')).toContainText(EDIT);
}

// The painted color of a token class, read from a probe so the check follows the theme.
function tokenColor(page: Page, className: string): Promise<string> {
  return page.evaluate((name) => {
    const probe = document.createElement('span');

    probe.className = name;
    document.body.append(probe);
    const color = getComputedStyle(probe).color;

    probe.remove();

    return color;
  }, className);
}

test.describe('Code editor window test run fields', () => {
  for (const field of ['[data-test-run-args]', '[data-test-event-field="user"]']) {
    test(`Esc in ${field} leaves the field and keeps the editor open`, async ({ page }) => {
      await openScript(page);
      await pickEvent(page, 'Chat command');
      await page.locator('[data-test-run-values]').click();

      await page.locator(field).fill('x');
      await page.locator(field).press('Escape');

      await expect(page.locator('[data-code-editor-window]')).toHaveCount(1);
      expect(await page.evaluate(() => window.closes)).toBe(0);

      // The same Esc in the code still closes the editor.
      await page.locator('[data-editor-host] .view-line').first().click();
      await page.keyboard.press('Escape');

      await expect(page.locator('[data-code-editor-window]')).toHaveCount(0);
    });
  }
});

test.describe('Code editor window console', () => {
  test('every console level is one row with its level, a time and the source line', async ({ page }) => {
    await openScript(page);
    await openTool(page, 'console');

    await page.evaluate((entries) => {
      for (const entry of entries) {
        window.editorLog(entry);
      }
    }, LEVEL_ENTRIES);

    const rows = consoleRows(page);

    await expect(rows).toHaveCount(6);
    await expect(rows.locator('[data-console-level]')).toHaveText(['log', 'info', 'warn', 'error', 'debug', 'log']);
    await expect(rows.locator('[data-console-text]')).toHaveText(LEVEL_ENTRIES.map((entry) => entry.text));
    await expect(rows.locator('[data-console-source]')).toHaveText(LEVEL_ENTRIES.map((entry) => entry.where));
    await expect(rows.locator('[data-console-time]').first()).toHaveText(TIME);
    await expect(rows.nth(2)).toHaveAttribute('data-level', 'warn');
    await expect(rows.nth(3)).toHaveAttribute('data-level', 'error');
    // Each level carries an icon beside its word, so color is never the only cue.
    await expect(rows.locator('svg')).toHaveCount(6);
    await expect(rows.nth(3).locator('[data-console-level]')).toHaveCSS('color', await tokenColor(page, 'text-destructive'));
    await expect(page.locator('[data-console-empty]')).toBeHidden();
  });

  test('Clear empties the panel', async ({ page }) => {
    await openScript(page);
    await runTest(page, result({ timeline: consoleTimeline(['one', 'two', 'three']) }));
    await expect(consoleRows(page)).toHaveCount(3);

    await page.locator('[data-console-clear]').click();

    await expect(consoleRows(page)).toHaveCount(0);
    await expect(page.locator('[data-console-empty]')).toBeVisible();
    await expect(page.locator('[data-console-empty]')).toHaveText('Nothing logged yet.');
  });

  test('a log loop keeps only the last 500 rows', async ({ page }) => {
    await openScript(page);
    const loop = Array.from({ length: 600 }, (_, index) =>
      `loop ${index}`);

    await runTest(page, result({ timeline: consoleTimeline(loop) }));

    const rows = consoleRows(page);

    await expect(rows.last()).toHaveAttribute('data-text', 'loop 599');
    await expect(rows).toHaveCount(500);
    await expect(rows.first().locator('[data-console-text]')).toHaveText('loop 100');
  });
});

test.describe('Code editor window test run panel', () => {
  test('the panel shows the variables the script set and its console lines', async ({ page }) => {
    await openScript(page);

    await runTest(page, result({
      chatOutput: ['hello'],
      variablesSet: { mood: 'happy' },
      console: ['mood is happy', 'warn: careful'],
    }));

    await expect(page.locator('[data-test-run-status]')).toHaveText('Success: 3ms, 0 host call(s)');
    await expect(page.locator('[data-test-run-status]')).toHaveAttribute('data-ok', 'true');
    await expect(page.locator('[data-test-run-section="chat"] [data-test-run-line]')).toHaveText(['hello']);
    await expect(page.locator('[data-test-run-section="variables"] [data-test-run-line]')).toHaveText(['mood = happy']);

    await expect(page.locator('[data-test-run-section="console"] [data-test-run-line]'))
      .toHaveText(['mood is happy', 'warn: careful']);

    // The run's console lines fill the console panel too, as log rows.
    await expect(consoleRows(page).locator('[data-console-text]')).toHaveText(['mood is happy', 'warn: careful']);
    await expect(consoleRows(page).locator('[data-console-level]')).toHaveText(['log', 'log']);
  });

  test('a run with a timeline lists it in order with its tags, and the next run replaces the console', async ({ page }) => {
    await openScript(page);
    await runTest(page, result({ timeline: consoleTimeline(['old line']) }));
    await expect(consoleRows(page)).toHaveCount(1);

    await runTest(page, result({
      timeline: [
        {
          seq: 1,
          kind: 'console',
          text: 'thinking',
        },
        {
          seq: 2,
          kind: 'chat',
          text: 'hi kitte',
        },
        {
          seq: 3,
          kind: 'effect',
          text: 'tts.speak',
        },
      ],
      variablesSet: {},
    }));

    await expect(page.locator('[data-test-run-section="timeline"] [data-test-run-line]'))
      .toHaveText(['1  [Console]  thinking', '2  [Chat]  hi kitte', '3  [Effect]  tts.speak']);

    await expect(page.locator('[data-test-run-section="variables"]')).toContainText('(none)');
    await expect(page.locator('[data-test-run-section="chat"]')).toHaveCount(0);
    await expect(consoleRows(page).locator('[data-console-text]')).toHaveText(['thinking']);
  });

  test('an event runs with nothing typed, and only the changed values go into the request', async ({ page }) => {
    await openScript(page);
    await pickEvent(page, 'Cheer');
    await expect(page.locator('[data-test-run-args]')).toHaveCount(0);
    await runTest(page, result({}));

    await page.locator('[data-test-run-values]').click();
    const viewer = page.locator('[data-test-event-field="user"]');
    const bits = page.locator('[data-test-event-field="bits"]');

    await expect(page.locator('[data-test-event-field="user.name"]')).toHaveCount(0);
    await expect(viewer).toHaveValue('Kitte');
    await viewer.fill('BitBaron');
    await page.locator('[data-test-event-field="anonymous"]').click();
    // An emptied number goes back to the event's own.
    await bits.fill('');
    await bits.blur();
    await expect(bits).toHaveValue('500');
    await page.locator('[data-test-run-role]').click();
    await page.getByRole('option', { name: 'Moderator', exact: true }).click();
    await runTest(page, result({}));

    const [plain, changed] = await page.evaluate(() => window.testRuns);

    expect(plain).toMatchObject({ trigger: 'CheerEvent', args: [] });
    expect(plain?.variables).toEqual({});
    expect(changed).toMatchObject({ trigger: 'CheerEvent', role: 'moderator' });

    expect(changed?.variables).toEqual({
      user: 'BitBaron',
      'user.name': 'bitbaron',
      anonymous: 'true',
    });
  });

  test('a chat command takes the words after it', async ({ page }) => {
    await openScript(page);
    await pickEvent(page, 'Chat command');
    await page.locator('[data-test-run-args]').fill('  one   two ');

    await runTest(page, result({}));

    const request = await page.evaluate(() => window.testRuns[0]);

    expect(request).toMatchObject({ trigger: 'command', args: ['one', 'two'] });
    expect(request?.variables).toEqual({});
  });
});

test.describe('Code editor window test run of unsaved code', () => {
  test('an unsaved edit runs in a test run and nothing goes live', async ({ page }) => {
    await openScript(page);
    await typeAnEdit(page);

    await runTest(page, result({ chatOutput: ['unsaved ran'] }));

    const sent = await page.evaluate(() => window.testRuns[0]?.files['index.js']);

    expect(sent).toContain(EDIT);
    expect(await savedCount(page)).toBe(0);
    await expect(page.locator('[data-test-run-section="chat"] [data-test-run-line]')).toHaveText(['unsaved ran']);

    // Positive control: Save & Compile in the same window does reach the save callback.
    await page.locator('[data-editor-save]').click();
    await expect.poll(() => savedCount(page)).toBe(1);
  });

  test('a compile error in the sent files fails the run at its line and stores nothing', async ({ page }) => {
    await openScript(page);
    await typeAnEdit(page);

    await runTest(page, result({
      success: false,
      error: 'Unexpected token ;',
      durationMs: 0,
      errors: [{
        message: 'Unexpected token ;',
        file: 'index.js',
        line: 3,
        column: 12,
      }],
    }));

    await expect(page.locator('[data-test-run-status]')).toHaveText('Failed: Unexpected token ;');
    await expect(page.locator('[data-test-run-status]')).toHaveCSS('color', await tokenColor(page, 'text-destructive'));

    expect(await runMarkers(page)).toEqual([{
      file: 'index.js',
      line: 3,
      column: 12,
      message: 'Unexpected token ;',
    }]);

    expect(await savedCount(page)).toBe(0);
  });
});

test.describe('Code editor window test run markers', () => {
  test('a test run that threw underlines the line it threw on', async ({ page }) => {
    await openScript(page);

    await runTest(page, result({
      success: false,
      error: 'boom',
      errors: [THREW],
    }));

    expect(await runMarkers(page)).toEqual([{
      file: 'index.js',
      line: 3,
      column: 7,
      message: 'boom',
    }]);

    await expect(page.locator('[data-editor-host] .squiggly-error')).toHaveCount(1);
    // The run brought Console up; the error waits in Problems, its count on the stripe icon.
    await expect(page.locator('[data-tool-stripe] [data-tool="problems"] [data-tool-badge]')).toHaveText('1');
    await openTool(page, 'problems');
    await expect(page.locator('[data-editor-problem]', { hasText: 'boom' })).toContainText('index.js:3:7');
    await expect(page.locator('[data-test-run-stats]')).toHaveText('Ran 3ms, 0 host call(s)');
  });

  test('a clean test run clears the old underline and leaves the build error', async ({ page }) => {
    await openScript(page);

    await page.evaluate((error) => {
      window.nextFeedback = {
        ok: false,
        message: '1 error',
        errors: [error],
      };
    }, LINE_TWO_BUILD_ERROR);

    await page.locator('[data-editor-save]').click();
    await expect(page.locator('[data-compile-result]')).toHaveText('1 error');

    await runTest(page, result({
      success: false,
      error: 'boom',
      errors: [THREW],
    }));

    expect(await runMarkers(page)).toHaveLength(1);

    await runTest(page, result({ success: true }));

    expect(await runMarkers(page)).toEqual([]);

    // Positive control: the build error of the compile is a separate source and stays.
    expect(await buildMarkers(page)).toEqual([{
      file: 'index.js',
      line: 2,
      column: 1,
      message: 'x',
    }]);

    await openTool(page, 'problems');
    await expect(page.locator('[data-editor-problem]')).toHaveCount(1);
  });
});
