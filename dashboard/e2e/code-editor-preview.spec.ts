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

// The code editor window's live widget preview. Ported from the server editor's E2E tests (EditorPreviewTests,
// EditorPreviewErrorTests, EditorPreviewTtsTests). An event is fired through the window's exposed fire(); the
// fire bar and its optional-chained case are in code-editor-fire-bar.spec.ts. The fixture's fake
// preview action host stands in for the API. Every request to another host is refused, so the preview must
// run from the npm packages the dev server serves.
import { expect, test, type Page } from '@playwright/test';
import type { EditorLibrary } from '@/components/code-editor/library-files';
import type { EditorFiles, PreviewActionRequest } from '@/composables/useEditorBridge';
import type { JsonObject } from '@/lib/json';
import { serveLikeTheBot, widgetFrame } from './preview-frame';

const PAGE_URL = '/e2e/fixtures/code-editor-window.html';
const BUILD_TIMEOUT = { timeout: 60_000 } as const;
const CLIP_URL = 'data:audio/wav;base64,UklGRg==';

type WidgetPayload = {
  files: EditorFiles;
  entry: string;
  language: string;
  libraries?: EditorLibrary[];
  widget?: {
    id: string;
    name: string;
    settings: JsonObject;
  };
  previewHost?: 'success' | 'error' | 'silent';
};

const ALERTS_WIDGET = [
  '<!doctype html>',
  '<html><head></head><body><p id="out">waiting</p>',
  '<script>',
  'NomNomz.on(\'follow\', function (d) {',
  '    document.getElementById(\'out\').textContent = NomNomz.widget.name + \' \' + NomNomz.settings.color + \' \' + d.user_name;',
  '    NomNomz.actions.invoke(\'obs_switch_scene\', { scene: \'BRB\' });',
  '});',
  'NomNomz.on(\'cheer\', function () { throw new Error(\'boom\'); });',
  '</script></body></html>',
].join('\n');

const BOOM_INDEX = [
  '<script setup lang="ts">',
  'import Boom from \'./components/Boom.vue\'',
  '</script>',
  '<template><Boom /></template>',
].join('\n');

// The throw is on line 4.
const BOOM = [
  '<script setup lang="ts">',
  'import { ref } from \'vue\'',
  'const n = ref(1)',
  'throw new Error(\'kaboom \' + n.value)',
  '</script>',
  '<template><p>never</p></template>',
].join('\n');

const MISSING_IMPORT = '<script setup lang="ts">\nimport Missing from \'./nope.vue\'\n</script>\n<template><Missing /></template>\n';
const FIXED_INDEX = '<template><p id="fine">fine</p></template>\n<script setup lang="ts">\nconst a = 1\n</script>\n';

const SHELL_INDEX = [
  '<script setup lang="ts">',
  'import { ref } from \'vue\'',
  'import Banner from \'./components/Banner.vue\'',
  'import Badge from \'./components/Badge.vue\'',
  'const who = ref(\'kitte\')',
  '</script>',
  '<template><div><Banner :who="who" /><Badge /></div></template>',
].join('\n');

const BANNER = '<script setup lang="ts">\ndefineProps<{ who: string }>()\n</script>\n<template><h1 class="banner">Hello {{ who }}</h1></template>';

const LIBRARY_INDEX = [
  '<script setup lang="ts">',
  'import { greet } from \'@lib/greetings\'',
  '</script>',
  '<template><p id="greeting">{{ greet(\'kitte\') }}</p></template>',
].join('\n');

const BADGE = [
  '<script setup lang="ts">',
  'const label = \'live\'',
  '</script>',
  '<template><span class="badge">{{ label }}</span></template>',
  '<style scoped>',
  '.badge { color: red; }',
  '</style>',
].join('\n');

const LOGO_INDEX = '<script setup lang="ts">\nimport Logo from \'./components/Logo.vue\'\n</script>\n<template><Logo /></template>\n';

// Every script shape a valid SFC can have. Vue's parser drops an empty <script setup>, so it counts as none.
const SFC_SCRIPT_SHAPES = {
  'no script': '<template><span class="logo">nnz</span></template>\n<style scoped>.logo { color: red; }</style>',
  'an empty script setup': '<script setup lang="ts"></script>\n<template><span class="logo">nnz</span></template>',
  'an options script': '<script lang="ts">\nexport default { data: () => ({ word: \'nnz\' }) }\n</script>\n<template><span class="logo">{{ word }}</span></template>',
  'a script and a script setup': '<script lang="ts">\nexport const word = \'nnz\'\n</script>\n<script setup lang="ts">\nconst shown = word\n</script>\n<template><span class="logo">{{ shown }}</span></template>',
} as const satisfies Record<string, string>;

// Audio is replaced by a recorder, so the test reads what the frame tried to play through the console; the
// timeout is shortened through the SDK's test hook. The result is logged on line 10.
const SPEAKER_WIDGET = [
  '<!doctype html><html><head></head><body><p id="ready">ready</p>',
  '<script>',
  'window.Audio = function (src) {',
  '  console.log(\'audio src=\' + src);',
  '  this.play = function () { console.log(\'audio play\'); return Promise.resolve(); };',
  '};',
  'window.__nnzPreviewActionTimeoutMs = 600;',
  'window.NomNomz.actions.invoke(\'tts_synthesize\', { text: \'hello {user}\' }, { user: \'kitte\' })',
  '  .then(function (r) {',
  '    console.log(\'result success=\' + r.success + \' code=\' + r.errorCode);',
  '    if (r.success) new Audio(r.variables[\'tts.audioUrl\']).play();',
  '  });',
  '</script></body></html>',
].join('\n');

test.use({ headless: true });
test.describe.configure({ timeout: 90_000 });

// Only the dev server may answer: a CDN request fails the test instead of quietly loading a runtime. The
// pages carry the deployed bot's policies, so a preview the live dashboard would block fails here too.
test.beforeEach(async ({ page }) => {
  await page.route((url) => url.hostname !== 'localhost', (route) =>
    route.abort());

  await serveLikeTheBot(page, PAGE_URL);
});

async function openWidget(page: Page, payload: WidgetPayload, theme = 'dark'): Promise<void> {
  await page.goto(`${PAGE_URL}?theme=${theme}`);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((next) => window.prepareWindow({ title: 'Preview', ...next }), payload);

  await page.locator('#opener').click();
  await expect(page.locator('[data-widget-preview]')).toBeVisible();
}

function openHtml(page: Page, html: string, extra: Partial<WidgetPayload> = {}): Promise<void> {
  return openWidget(page, {
    files: { 'index.html': html },
    entry: 'index.html',
    language: 'vanilla-js',
    ...extra,
  });
}

function openVue(page: Page, index: string, files: EditorFiles = {}, theme = 'dark'): Promise<void> {
  return openWidget(page, {
    files: { 'index.vue': index, ...files },
    entry: 'index.vue',
    language: 'vue',
  }, theme);
}

const frame = widgetFrame;
const overlay = (page: Page) => page.locator('[data-preview-error]');
const logRows = (page: Page) => page.locator('[data-preview-log-row]');
const consoleTexts = (page: Page) => page.locator('[data-console-row] [data-console-text]');

function cursorOf(page: Page) {
  return page.evaluate(() => {
    const editor = window.monaco.editor.getEditors()[0];

    return { path: editor?.getModel()?.uri.path, line: editor?.getPosition()?.lineNumber };
  });
}

function previewActions(page: Page): Promise<PreviewActionRequest[]> {
  return page.evaluate(() => window.previewActions);
}

test.describe('Code editor widget preview', () => {
  test('a fired event reaches the widget and the action it would run is logged', async ({ page }) => {
    await openHtml(page, ALERTS_WIDGET, { widget: {
      id: 'w-1',
      name: 'Alerts',
      settings: { color: 'red' },
    } });

    // The frame must be rendered with the SDK before a fired event has a handler to reach.
    await expect(frame(page).locator('#out')).toHaveText('waiting', BUILD_TIMEOUT);

    await page.evaluate(() => window.editorFire('follow', { user_name: 'kitte' }));

    await expect(frame(page).locator('#out')).toHaveText('Alerts red kitte');
    await expect(logRows(page)).toHaveText(['Fired follow', 'Would run obs_switch_scene {"scene":"BRB"}']);
    await expect(logRows(page).nth(1)).toHaveAttribute('data-kind', 'action');
  });

  test('a handler that throws is shown in the log', async ({ page }) => {
    await openHtml(page, ALERTS_WIDGET, { widget: {
      id: 'w-1',
      name: 'Alerts',
      settings: { color: 'red' },
    } });

    await expect(frame(page).locator('#out')).toHaveText('waiting', BUILD_TIMEOUT);

    await page.evaluate(() => window.editorFire('cheer', { bits: 100 }));

    await expect(logRows(page)).toHaveText(['Fired cheer', 'on(\'cheer\') handler: boom']);
    await expect(page.locator('[data-preview-log-row][data-kind="error"]')).toHaveCount(1);
    await expect(overlay(page)).toContainText('on(\'cheer\') handler: boom');
    await expect(frame(page).locator('#out')).toHaveText('waiting');
  });

  test('a component that throws shows the message and line and a click moves the cursor', async ({ page }) => {
    await openVue(page, BOOM_INDEX, { 'components/Boom.vue': BOOM });

    await expect(overlay(page)).toBeVisible(BUILD_TIMEOUT);
    await expect(overlay(page)).toHaveAttribute('data-kind', 'run');
    await expect(overlay(page)).toContainText('kaboom 1');
    await expect(overlay(page).locator('[data-preview-error-where]')).toHaveText('components/Boom.vue:4');

    await overlay(page).locator('[data-preview-error-main]').click();

    await expect.poll(() => cursorOf(page)).toEqual({ path: '/components/Boom.vue', line: 4 });
  });

  test('a widget that uses VueUse runs in the preview', async ({ page }) => {
    await openVue(page, `<script setup lang="ts">
import { toRef, useCounter } from '@vueuse/core';

const { count, inc } = useCounter(1);
const shown = toRef(() => count.value);

inc(4);
</script>

<template>
  <p id="count">
    {{ shown }}
  </p>
</template>
`);

    await expect(frame(page).locator('#count')).toHaveText('5', BUILD_TIMEOUT);
  });

  // Stoney 2026-12-08: "line 138 does not contain an array..." (it named the closing tag).
  test('a v-for over a number that is not whole names the line of that v-for', async ({ page }) => {
    await openVue(page, `<script setup lang="ts">
const height = 1080;
</script>

<template>
  <div>
    <div
      v-for="r in (height / 70 + 1)"
      :key="r"
    >
      {{ r }}
    </div>
  </div>
</template>
`);

    await expect(overlay(page)).toBeVisible(BUILD_TIMEOUT);
    await expect(overlay(page)).toContainText('Invalid array length');
    await expect(overlay(page).locator('[data-preview-error-where]')).toHaveText('index.vue:8');
  });

  test('a build error shows over the preview, jumps to its line and clears on the next good build', async ({ page }) => {
    await openVue(page, MISSING_IMPORT);

    await expect(overlay(page)).toBeVisible(BUILD_TIMEOUT);
    await expect(overlay(page)).toHaveAttribute('data-kind', 'build');
    await expect(overlay(page)).toContainText('nope.vue');
    await expect(overlay(page).locator('[data-preview-error-where]')).toHaveText('index.vue:2');

    await overlay(page).locator('[data-preview-error-main]').click();
    await expect.poll(() => cursorOf(page)).toEqual({ path: '/index.vue', line: 2 });

    await page.evaluate((source) => window.monaco.editor
      .getModel(window.monaco.Uri.file('/index.vue'))
      ?.setValue(source), FIXED_INDEX);

    await expect(overlay(page)).toBeHidden({ timeout: 30_000 });
    await expect(frame(page).locator('#fine')).toHaveText('fine');
  });

  test('an unhandled promise rejection in the widget shows over the preview', async ({ page }) => {
    await openHtml(page, '<!doctype html><html><head></head><body><script>Promise.reject(new Error(\'late failure\'));</script></body></html>');

    await expect(overlay(page)).toContainText('late failure', BUILD_TIMEOUT);
    await expect(overlay(page)).toHaveAttribute('data-kind', 'run');
    await expect(logRows(page)).toHaveText(['late failure']);
  });

  test('a multi-file vue widget with sibling imports renders content and shows no error', async ({ page }) => {
    await openVue(page, SHELL_INDEX, { 'components/Banner.vue': BANNER, 'components/Badge.vue': BADGE });

    await expect(frame(page).locator('.banner')).toHaveText('Hello kitte', BUILD_TIMEOUT);
    await expect(frame(page).locator('.badge')).toHaveText('live');
    // The scoped style reached the badge: the SFC's <style scoped> was compiled and injected.
    await expect(frame(page).locator('.badge')).toHaveCSS('color', 'rgb(255, 0, 0)');
    await expect(overlay(page)).toBeHidden();
  });

  test('a vue widget runs the code of a library, and of the library that one uses', async ({ page }) => {
    await openWidget(page, {
      files: { 'index.vue': LIBRARY_INDEX },
      entry: 'index.vue',
      language: 'vue',
      libraries: [
        {
          slug: 'greetings',
          entry: 'index.ts',
          files: {
            'index.ts': 'import { loud } from \'@lib/loud\';\nimport { hello } from \'./words\';\nexport const greet = (name: string): string => loud(`${hello} ${name}`);\n',
            'words.ts': 'export const hello = \'hello\';\n',
          },
        },
        {
          slug: 'loud',
          entry: 'index.ts',
          files: { 'index.ts': 'export const loud = (text: string): string => `${text.toUpperCase()}!`;\n' },
        },
      ],
    });

    await expect(frame(page).locator('#greeting')).toHaveText('HELLO KITTE!', BUILD_TIMEOUT);
    await expect(overlay(page)).toBeHidden();
  });

  test('an import of a library that does not exist is a build error on its line', async ({ page }) => {
    await openVue(page, LIBRARY_INDEX);

    await expect(overlay(page)).toContainText('@lib/greetings', BUILD_TIMEOUT);
    await expect(overlay(page).locator('[data-preview-error-where]')).toHaveText('index.vue:2');
  });

  for (const [shape, logo] of Object.entries(SFC_SCRIPT_SHAPES)) {
    test(`a child component with ${shape} renders in the preview`, async ({ page }) => {
      await openVue(page, LOGO_INDEX, { 'components/Logo.vue': logo });

      await expect(frame(page).locator('.logo')).toHaveText('nnz', BUILD_TIMEOUT);
      await expect(overlay(page)).toBeHidden();
    });
  }
});

test.describe('Code editor widget preview speech', () => {
  async function openSpeaker(page: Page, previewHost: WidgetPayload['previewHost']): Promise<void> {
    await openHtml(page, SPEAKER_WIDGET, { widget: {
      id: 'w-1',
      name: 'Speaker',
      settings: {},
    }, previewHost });

    await expect(frame(page).locator('#ready')).toHaveText('ready', BUILD_TIMEOUT);
  }

  // The Console is a tool window of its own, closed until asked for; its icon counts the errors while it is closed.
  const consoleIcon = (page: Page) => page.locator('[data-tool-stripe] [data-tool="console"]');

  async function openConsole(page: Page): Promise<void> {
    await consoleIcon(page).click();
    await expect(page.locator('[data-tool-window="console"]')).toBeVisible();
  }

  test('a successful host reply hands the clip to the widget, which alone plays it', async ({ page }) => {
    await openSpeaker(page, 'success');
    await openConsole(page);

    await expect(consoleTexts(page)).toContainText(['result success=true code=null', `audio src=${CLIP_URL}`, 'audio play'], BUILD_TIMEOUT);
    await expect(consoleTexts(page).filter({ hasText: 'audio play' })).toHaveCount(1);
    await expect(page.locator('[data-console-row]').filter({ hasText: 'result success=true' }).locator('[data-console-source]')).toHaveText('index.html:10');
    await expect(page.locator('[data-preview-log-row][data-kind="action"]')).toHaveText(['Ran tts_synthesize {"text":"hello kitte"}']);

    expect(await previewActions(page)).toEqual([expect.objectContaining({
      actionType: 'tts_synthesize',
      params: { text: 'hello {user}' },
      variables: { user: 'kitte' },
    })]);
  });

  test('a failed host reply is a console error naming the code', async ({ page }) => {
    await openSpeaker(page, 'error');

    await expect(consoleIcon(page).locator('[data-tool-badge]')).toHaveText('1', BUILD_TIMEOUT);
    await openConsole(page);

    const errorRow = page.locator('[data-console-row][data-level="error"]');

    await expect(errorRow).toContainText('TTS_NOT_CONFIGURED', BUILD_TIMEOUT);
    await expect(consoleTexts(page)).toContainText(['result success=false code=TTS_NOT_CONFIGURED']);
    await expect(consoleTexts(page).filter({ hasText: 'audio src=' })).toHaveCount(0);
    await expect(page.locator('[data-preview-log-row][data-kind="action"]')).toHaveText(['Failed tts_synthesize {"text":"hello kitte"}: TTS_NOT_CONFIGURED']);
  });

  test('no host reply times out with a console error', async ({ page }) => {
    await openSpeaker(page, 'silent');
    await openConsole(page);

    const errorRow = page.locator('[data-console-row][data-level="error"]');

    await expect(errorRow).toContainText('PREVIEW_ACTION_TIMEOUT', BUILD_TIMEOUT);
    await expect(consoleTexts(page)).toContainText(['result success=false code=PREVIEW_ACTION_TIMEOUT']);
    await expect(consoleTexts(page).filter({ hasText: 'audio src=' })).toHaveCount(0);
    expect(await previewActions(page)).toHaveLength(1);
  });
});
