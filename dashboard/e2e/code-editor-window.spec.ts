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

// The code editor window: build errors underline their file, and Close, Esc and the back button never throw away
// unsaved edits. Ported from the server editor's E2E tests (EditorBuildErrorMarkersTests, EditorUnsavedChangesTests,
// EditorHostCloseRequestTests); the host's close request is the phone back button here.
import { expect, test, type Page } from '@playwright/test';
import type { BuildError, CompileFeedback } from '@/composables/useEditorBridge';

const PAGE_URL = '/e2e/fixtures/code-editor-window.html';
const SOURCE = 'const a = 1;\nconst b = 2;\nconst c = 3;\nconst d = 4;\n';
const LIB = 'export const lib = 1;\nexport const two = 2;\n';
const EDIT = '// my edit';
// monaco.MarkerSeverity.Error
const ERROR_SEVERITY = 8;

const SEMICOLON_ERROR = {
  code: 'CS1002',
  message: '; expected',
  file: 'index.js',
  line: 4,
  column: 3,
} as const satisfies BuildError;

const LIB_ERROR = {
  message: 'bad import',
  file: 'src/lib.js',
  line: 2,
  column: 1,
} as const satisfies BuildError;

const LINE_TWO_ERROR = {
  message: 'x',
  file: 'index.js',
  line: 2,
  column: 1,
} as const satisfies BuildError;

const GHOST_ERROR = {
  message: 'x',
  file: 'nope/ghost.js',
  line: 1,
  column: 1,
} as const satisfies BuildError;

test.use({ headless: true });
test.describe.configure({ timeout: 60_000 });

type BuildMarker = {
  file: string;
  line: number;
  column: number;
  endColumn: number;
  severity: number;
  message: string;
};

async function openWindow(page: Page, files: Record<string, string>, theme = 'dark'): Promise<void> {
  // These tests are about the window; a save with the strict rules on has its own test below.
  await page.addInitScript(() => localStorage.setItem('nnz.editor.strictRules', 'false'));
  await page.goto(`${PAGE_URL}?theme=${theme}`);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((payload) => window.prepareWindow(payload), {
    title: 'Chat greeter',
    files,
    entry: 'index.js',
  });

  await page.locator('#opener').click();
  await expect(page.locator('[data-editor-host] .view-line').first()).toBeVisible();
}

const openProject = (page: Page, theme?: string) =>
  openWindow(page, { 'index.js': SOURCE, 'src/lib.js': LIB }, theme);

async function compile(page: Page, feedback: CompileFeedback): Promise<void> {
  await page.evaluate((next) => {
    window.nextFeedback = next;
  }, feedback);

  await page.locator('[data-editor-save]').click();
  await expect(page.locator('[data-compile-result]')).toHaveText(feedback.message);
}

function buildMarkers(page: Page): Promise<BuildMarker[]> {
  return page.evaluate(() => window.monaco.editor.getModelMarkers({ owner: 'nnz-build' }).map((marker) => ({
    file: marker.resource.path.slice(1),
    line: marker.startLineNumber,
    column: marker.startColumn,
    endColumn: marker.endColumn,
    severity: marker.severity,
    message: marker.message,
  })));
}

async function typeAnEdit(page: Page): Promise<void> {
  await page.locator('[data-editor-host] .view-line').first().click();
  await page.keyboard.press('End');
  await page.keyboard.type(EDIT);
  await expect(page.locator('[data-editor-host] .view-lines')).toContainText(EDIT);
}

const confirm = (page: Page) => page.getByRole('alertdialog');
const closes = (page: Page) => page.evaluate(() => window.closes);
const editorWindow = (page: Page) => page.locator('[data-code-editor-window]');
// The phone back button: a history step back, which the dashboard's back handling turns into a close request.
const pressBack = (page: Page) => page.evaluate(() => history.back());

test.describe('Code editor window build errors', () => {
  test('a build error underlines the entry file at its line and column', async ({ page }) => {
    await openProject(page);

    await compile(page, {
      ok: false,
      message: '1 error',
      errors: [SEMICOLON_ERROR],
    });

    const markers = await buildMarkers(page);

    expect(markers).toHaveLength(1);

    expect(markers[0]).toMatchObject({
      file: 'index.js',
      line: 4,
      column: 3,
      severity: ERROR_SEVERITY,
      message: '; expected',
    });

    expect(markers[0]!.endColumn).toBeGreaterThan(markers[0]!.column);
    await expect(page.locator('[data-editor-host] .squiggly-error')).toHaveCount(1);
    await expect(page.locator('[data-editor-problem]', { hasText: '; expected' })).toContainText('index.js:4:3');
    await expect(page.locator('[data-compile-result]')).toHaveCSS('color', await destructiveColor(page));
  });

  test('an error in a second project file marks that file while it is not open', async ({ page }) => {
    await openProject(page);

    await compile(page, {
      ok: false,
      message: '2 errors',
      errors: [
        LIB_ERROR,
        { message: 'no file', line: 1 },
        { message: 'no line', file: 'index.js' },
      ],
    });

    const markers = await buildMarkers(page);

    expect(markers).toHaveLength(2);
    expect(markers.find((marker) => marker.file === 'src/lib.js')).toMatchObject({ line: 2, column: 1 });

    expect(markers.find((marker) => marker.file === 'index.js')).toMatchObject({
      line: 1,
      column: 1,
      message: 'no file',
    });

    await expect(page.locator('[data-editor-problem]', { hasText: 'bad import' })).toContainText('src/lib.js:2:1');
  });

  test('the next compile result clears the build markers', async ({ page }) => {
    await openProject(page);

    await compile(page, {
      ok: false,
      message: '1 error',
      errors: [LINE_TWO_ERROR],
    });

    expect(await buildMarkers(page)).toHaveLength(1);
    await expect(page.locator('[data-editor-host] .squiggly-error')).toHaveCount(1);

    await compile(page, { ok: true, message: 'compiled' });

    expect(await buildMarkers(page)).toEqual([]);
    await expect(page.locator('[data-editor-host] .squiggly-error')).toHaveCount(0);
    await expect(page.locator('[data-editor-problem]')).toHaveCount(0);
  });

  test('an error naming a file the project lacks adds no marker and no model', async ({ page }) => {
    await openProject(page);
    const before = await page.evaluate(() => window.monaco.editor.getModels().length);

    await compile(page, {
      ok: false,
      message: '1 error',
      errors: [GHOST_ERROR],
    });

    expect(await buildMarkers(page)).toEqual([]);
    expect(await page.evaluate(() => window.monaco.editor.getModels().length)).toBe(before);
    await expect(page.locator('[data-editor-problem]')).toHaveCount(0);
  });
});

// The painted color of the destructive token, read from a probe so the check follows the theme.
function destructiveColor(page: Page): Promise<string> {
  return page.evaluate(() => {
    const probe = document.createElement('span');

    probe.className = 'text-destructive';
    document.body.append(probe);
    const color = getComputedStyle(probe).color;

    probe.remove();

    return color;
  });
}

test.describe('Code editor window unsaved changes', () => {
  test('Esc with unsaved edits asks first, and Keep editing leaves the edits', async ({ page }) => {
    await openProject(page);
    await typeAnEdit(page);

    await page.keyboard.press('Escape');

    await expect(confirm(page)).toBeVisible();
    await expect(confirm(page).getByRole('button', { name: 'Keep editing' })).toBeVisible();
    await expect(confirm(page).getByRole('button', { name: 'Discard changes' })).toBeVisible();
    expect(await closes(page)).toBe(0);

    await confirm(page).getByRole('button', { name: 'Keep editing' }).click();

    await expect(confirm(page)).toBeHidden();
    await expect(editorWindow(page)).toBeVisible();
    expect(await closes(page)).toBe(0);
    const text = await page.evaluate(() => window.monaco.editor.getModel(window.monaco.Uri.file('/index.js'))?.getValue());

    expect(text).toContain(EDIT);
  });

  test('Discard closes after the Close button asked', async ({ page }) => {
    await openProject(page);
    await typeAnEdit(page);

    await page.locator('[data-editor-close]').click();

    await expect(confirm(page)).toBeVisible();
    expect(await closes(page)).toBe(0);

    await confirm(page).getByRole('button', { name: 'Discard changes' }).click();

    await expect(editorWindow(page)).toHaveCount(0);
    expect(await closes(page)).toBe(1);
  });

  test('Esc while the confirm shows keeps editing and never closes', async ({ page }) => {
    await openProject(page);
    await typeAnEdit(page);
    await page.keyboard.press('Escape');
    await expect(confirm(page)).toBeVisible();

    await page.keyboard.press('Escape');

    await expect(confirm(page)).toBeHidden();
    await expect(editorWindow(page)).toBeVisible();
    expect(await closes(page)).toBe(0);
  });

  test('a file with no edits closes at once on Esc and on the Close button, and focus returns to the opener', async ({ page }) => {
    await openProject(page);

    await page.keyboard.press('Escape');

    await expect(editorWindow(page)).toHaveCount(0);
    expect(await closes(page)).toBe(1);
    await expect(page.locator('#opener')).toBeFocused();

    await page.locator('#opener').click();
    await page.locator('[data-editor-close]').click();

    await expect(editorWindow(page)).toHaveCount(0);
    expect(await closes(page)).toBe(2);
    await expect(confirm(page)).toHaveCount(0);
  });

  test('after a saved compile the edits are safe and Esc closes at once', async ({ page }) => {
    await openProject(page);
    await typeAnEdit(page);
    await compile(page, { ok: true, message: 'ok' });
    await expect(page.locator('[data-editor-save]')).toBeEnabled();

    await page.keyboard.press('Escape');

    await expect(editorWindow(page)).toHaveCount(0);
    expect(await closes(page)).toBe(1);
    await expect(confirm(page)).toHaveCount(0);
    expect(await page.evaluate(() => window.savedFiles.at(-1)?.['index.js'])).toContain(EDIT);
  });
});

// Stoney 2026-12-08: "You're supposed to keep changes in local state"
test.describe('Code editor window unsaved code after a reload', () => {
  const banner = (page: Page) => page.locator('[data-draft-banner]');

  async function openDraftProject(page: Page, files: Record<string, string>): Promise<void> {
    await page.goto(PAGE_URL);
    await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

    await page.evaluate((payload) => window.prepareWindow(payload), {
      title: 'Chat greeter',
      files,
      entry: 'index.js',
      draftKey: 'widget.w1',
    });

    await page.locator('#opener').click();
    await expect(page.locator('[data-editor-host] .view-line').first()).toBeVisible();
  }

  const PROJECT = { 'index.js': SOURCE, 'src/lib.js': LIB } as const;

  test('is offered back, and Restore puts it in the editor, still unsaved', async ({ page }) => {
    await openDraftProject(page, PROJECT);
    await expect(banner(page)).toHaveCount(0);
    await typeAnEdit(page);

    // Straight after the last key: the reload itself must write the draft.
    await openDraftProject(page, PROJECT);

    await expect(banner(page)).toBeVisible();
    await expect(page.locator('[data-draft-stale]')).toHaveCount(0);
    await expect(page.locator('[data-editor-host] .view-lines')).not.toContainText(EDIT);
    await page.locator('[data-draft-restore]').click();

    await expect(banner(page)).toHaveCount(0);
    await expect(page.locator('[data-editor-host] .view-lines')).toContainText(EDIT);
    await page.locator('[data-editor-close]').click();
    await expect(confirm(page)).toBeVisible();
  });

  test('warns when the saved code changed since, and Discard throws the draft away', async ({ page }) => {
    await openDraftProject(page, PROJECT);
    await typeAnEdit(page);
    await openDraftProject(page, { 'index.js': 'const newer = 1;\n' });

    await expect(page.locator('[data-draft-stale]')).toBeVisible();
    await page.locator('[data-draft-discard]').click();
    await expect(banner(page)).toHaveCount(0);

    await openDraftProject(page, PROJECT);
    await expect(banner(page)).toHaveCount(0);
  });

  test('is gone after a save, and after Discard changes on close', async ({ page }) => {
    await openDraftProject(page, PROJECT);
    await typeAnEdit(page);
    await compile(page, { ok: true, message: 'ok' });
    const saved = await page.evaluate(() => window.savedFiles.at(-1) ?? {});

    await openDraftProject(page, saved);
    await expect(banner(page)).toHaveCount(0);

    await typeAnEdit(page);
    await page.locator('[data-editor-close]').click();
    await confirm(page).getByRole('button', { name: 'Discard changes' }).click();
    await expect(editorWindow(page)).toHaveCount(0);

    await openDraftProject(page, saved);
    await expect(banner(page)).toHaveCount(0);
  });
});

test.describe('Code editor window save shortcut', () => {
  test('Ctrl+S in the code saves the edited files like Save & Compile', async ({ page }) => {
    await openProject(page);
    await typeAnEdit(page);
    expect(await page.evaluate(() => window.savedFiles.length)).toBe(0);

    await page.keyboard.press('Control+s');

    await expect(page.locator('[data-compile-result]')).toHaveText('Compiled');
    expect(await page.evaluate(() => window.savedFiles.at(-1)?.['index.js'])).toContain(EDIT);
  });

  // Stoney 2026-12-08: "strict mode is on so it should apply all fixes on save"
  for (const [strict, outcome] of [
    [true, 'on a save fixes the code first and keeps the cursor in its place'],
    [false, 'off a save leaves the code as it is'],
  ] as const) {
    test(`with Strict rules ${outcome}`, async ({ page }) => {
      await page.addInitScript((on) =>
        localStorage.setItem('nnz.editor.strictRules', String(on)), strict);

      await page.goto(PAGE_URL);
      await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

      await page.evaluate((payload) => window.prepareWindow(payload), {
        title: 'Chat greeter',
        files: { 'index.js': 'const one = 1\n\nuse(one)\n\tuse(two)\n' },
        entry: 'index.js',
      });

      await page.locator('#opener').click();
      await page.locator('[data-editor-host] .view-line').nth(2).click();
      await page.keyboard.press('Home');
      await page.keyboard.press('Control+s');
      await expect(page.locator('[data-compile-result]')).toHaveText('Compiled');

      expect(await page.evaluate(() => window.savedFiles.at(-1)?.['index.js'])).toBe(strict
        ? 'const one = 1;\n\nuse(one);\nuse(two);\n'
        : 'const one = 1\n\nuse(one)\n\tuse(two)\n');

      await page.keyboard.type('x');
      await expect(page.locator('[data-editor-host] .view-line').nth(2)).toContainText('xuse(one)');
    });
  }
});

test.describe('Code editor window back button', () => {
  test('back with unsaved edits shows the confirm and does not close until Discard', async ({ page }) => {
    await openProject(page);
    await typeAnEdit(page);

    await pressBack(page);

    await expect(confirm(page)).toBeVisible();
    expect(await closes(page)).toBe(0);

    await confirm(page).getByRole('button', { name: 'Discard changes' }).click();

    await expect(editorWindow(page)).toHaveCount(0);
    expect(await closes(page)).toBe(1);
  });

  test('back with no edits closes at once', async ({ page }) => {
    await openProject(page);

    await pressBack(page);

    await expect(editorWindow(page)).toHaveCount(0);
    expect(await closes(page)).toBe(1);
    await expect(confirm(page)).toHaveCount(0);
  });
});
