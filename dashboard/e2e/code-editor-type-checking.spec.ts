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

// The cases of server/tests/NomNomzBot.E2E.Tests/Editor/EditorTypeCheckingTests.cs, run against the dashboard
// workspace: same sources, same declarations, same diagnostic codes and lines. The SDK declarations are the
// server emitter's output (e2e/fixtures/sdk), so no API runs. The two React cases move to S-IDE-REAL-LIBS.
import { readdirSync, readFileSync } from 'node:fs';
import { expect, test, type Page } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/code-editor-workspace.html';
const LANGUAGE_SERVICE_TIMEOUT = 60_000;
// A settled worker reports once more after the first batch; give it that beat before reading.
const SETTLE_MS = 1_500;
const HINT_SEVERITY = 1;
const PROBE_NAME = 'nnzSettleProbe';
const MISSING_MODULE = '2307';
const PROPERTY_CODES = ['2339', '2551'];

// Planted-defect switch of the fixture ("?setup=off"), to prove each check can fail.
const PLANTED_DEFECT = process.env.PROOF_DEFECT ?? '';

const readSdk = (name: string): string =>
  readFileSync(new URL(`./fixtures/sdk/${name}.d.ts.txt`, import.meta.url), 'utf8');

// /api/v1/sdk/types.d.ts?context=script&trigger=command, and ?context=widget for a widget with one text setting.
const SCRIPT_SDK = readSdk('script-command');
const WIDGET_SDK = readSdk('widget-settings');
const WIDGET_SETTING_KEY = 'accentLabel';
const OVERLAY_SDK = readFileSync(new URL('../src/api/nnz-widget.d.ts', import.meta.url), 'utf8');
const SYSTEM_OVERLAYS = new URL(
  '../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/',
  import.meta.url,
);
const SCRIPT_TYPES = 'declare const bot: { args: string[] };';

test.use({ headless: true });
test.describe.configure({ timeout: 120_000 });

type OpenOptions = {
  language: string;
  entry: string;
  source: string;
  sdkTypes: string;
  sdkTypesUnavailable?: boolean;
  extraFiles?: Record<string, string>;
  libraries?: {
    slug: string;
    entry: string;
    files: Record<string, string>;
  }[];
};

async function openWorkspace(page: Page, options: OpenOptions): Promise<void> {
  // These tests are about types; code-editor-strict-rules.spec.ts covers the strict rules.
  await page.addInitScript(() => localStorage.setItem('nnz.editor.strictRules', 'false'));
  await page.goto(`${PAGE_URL}${PLANTED_DEFECT}`);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((payload) => window.openWorkspace(payload), {
    files: { [options.entry]: options.source, ...options.extraFiles },
    entry: options.entry,
    language: options.language,
    sdkTypes: options.sdkTypes,
    sdkTypesUnavailable: options.sdkTypesUnavailable ?? false,
    libraries: options.libraries,
  });

  await expect(page.locator('[data-editor-host] .view-line').first()).toBeVisible();
}

type Marker = {
  code: string;
  line: number;
  message: string;
  path: string;
};

// Every problem marker (a hint is not a problem) on the file, or on every file when no path is given.
async function markers(page: Page, path?: string): Promise<Marker[]> {
  return page.evaluate(([target, hint]) => {
    const filter = target === undefined
      ? {}
      : { resource: window.monaco.Uri.parse(`file:///${target}`) };

    return window.monaco.editor.getModelMarkers(filter)
      .filter((marker) => marker.severity > hint && !marker.resource.path.endsWith('.d.ts'))
      .map((marker) => ({
        code: String(typeof marker.code === 'object'
          ? marker.code.value
          : marker.code),
        line: marker.startLineNumber,
        message: marker.message,
        path: marker.resource.path.slice(1),
      }));
  }, [path, HINT_SEVERITY] as const);
}

// The codes on a file once at least `expected` have arrived: an early read is empty, not clean.
async function diagnosticCodes(page: Page, path: string, expected: number): Promise<string[]> {
  await expect
    .poll(async () => (await markers(page, path)).length, { timeout: LANGUAGE_SERVICE_TIMEOUT })
    .toBeGreaterThanOrEqual(expected);

  await page.waitForTimeout(SETTLE_MS);

  return (await markers(page, path)).map((marker) => marker.code);
}

async function diagnosticLines(page: Page, path: string): Promise<number[]> {
  return (await markers(page, path)).map((marker) => marker.line).sort((a, b) => a - b);
}

// Proves the language service has answered for a file, so an empty read after it is a real zero: an unknown
// name goes in, its marker must arrive, then the file goes back to its own text and the marker must leave.
async function settle(page: Page, path: string): Promise<void> {
  const original = await page.evaluate(([target, probe]) => {
    const model = window.monaco.editor.getModel(window.monaco.Uri.parse(`file:///${target}`));
    const before = model?.getValue() ?? '';
    const lines = model?.getLinesContent() ?? [];
    const closing = lines.findIndex((line) => line.trim().startsWith('</script'));
    const lineNumber = closing >= 0
      ? closing + 1
      : lines.length + 1;
    const range = {
      startLineNumber: lineNumber,
      startColumn: 1,
      endLineNumber: lineNumber,
      endColumn: 1,
    };
    const text = closing >= 0
      ? `${probe};\n`
      : `\n${probe};`;

    model?.applyEdits([{ range, text }]);

    return before;
  }, [path, PROBE_NAME] as const);

  const hasProbe = async (): Promise<boolean> =>
    (await markers(page, path)).some((marker) => marker.message.includes(PROBE_NAME));

  await expect.poll(hasProbe, { timeout: LANGUAGE_SERVICE_TIMEOUT }).toBe(true);

  await page.evaluate(([target, text]) => {
    window.monaco.editor.getModel(window.monaco.Uri.parse(`file:///${target}`))?.setValue(text);
  }, [path, original] as const);

  await expect.poll(hasProbe, { timeout: LANGUAGE_SERVICE_TIMEOUT }).toBe(false);
  await page.waitForTimeout(SETTLE_MS);
}

async function problemFiles(page: Page): Promise<string[]> {
  const places = await page.locator('[data-problem-where]').allInnerTexts();

  return places.map((place) => place.split(':')[0] ?? '');
}

async function expectNoMissingModule(page: Page, path: string): Promise<void> {
  await settle(page, path);

  const missing = (await markers(page)).filter((marker) => marker.code === MISSING_MODULE);

  expect(missing).toEqual([]);
  expect(await page.getByRole('region', { name: 'Problems' }).innerText()).not.toContain('Cannot find module');
}

const CHILD_COMPONENT = `<script setup lang="ts">
const props = defineProps<{ label: string }>();
</script>

<template>
  <p>{{ props.label }}</p>
</template>`;

// The same import patterns a real multi-component widget uses: an index that imports many sibling
// components, a component that imports a sibling component and a TypeScript helper, and a `../` import.
const MULTI_COMPONENT_WIDGET = {
  'components/Outer.vue': `<script setup lang="ts">
import { computed } from 'vue';
import Inner from './Inner.vue';
import Other from '../components/Other.vue';
import { shout } from '../helpers.ts';
import { mood } from '../lib/mood';
const text = computed<string>(() => shout(mood));
</script>

<template>
  <Inner :label="text" />
  <Other label="o" />
</template>`,
  'components/Inner.vue': CHILD_COMPONENT,
  'components/Other.vue': CHILD_COMPONENT,
  'components/Third.vue': CHILD_COMPONENT,
  'components/Fourth.vue': CHILD_COMPONENT,
  'helpers.ts': 'export function shout(text: string): string { return text.toUpperCase(); }',
  'lib/mood.ts': 'export const mood: string = \'calm\';',
} as const satisfies Record<string, string>;

const MULTI_COMPONENT_INDEX = `<script setup lang="ts">
import { ref } from 'vue';
import Outer from './components/Outer.vue';
import Inner from './components/Inner.vue';
import Third from './components/Third.vue';
import Fourth from './components/Fourth.vue';
import { shout } from './helpers';
import { mood } from './lib/mood.ts';
const active = ref<string>(shout(mood));
</script>

<template>
  <Outer /><Inner :label="active" /><Third label="3" /><Fourth label="4" />
</template>`;

test.describe('Code editor workspace type checking', () => {
  test('a script is checked strictly', async ({ page }) => {
    await openWorkspace(page, {
      language: 'script',
      entry: 'index.ts',
      source: `const first = bot.args.find(arg => arg.startsWith("@"));
first.length;
function shout(text) { return text; }
document.title;`,
      sdkTypes: SCRIPT_TYPES,
    });

    const codes = await diagnosticCodes(page, 'index.ts', 3);

    // A search can find nothing; a parameter without a type is an implicit any; the sandbox has no DOM.
    expect(codes).toContain('18048');
    expect(codes).toContain('7006');
    expect(codes).toContain('2584');
  });

  // A streamer who opens the code of a system overlay must not see errors that are not mistakes.
  test('the code of every system overlay has no problems', async ({ page }) => {
    test.setTimeout(240_000);

    const names = readdirSync(SYSTEM_OVERLAYS).filter((name) => name.endsWith('.vue'));
    const files = Object.fromEntries(names.map((name) =>
      [name, readFileSync(new URL(name, SYSTEM_OVERLAYS), 'utf8')]));
    const [entry = ''] = names;

    expect(names.length).toBeGreaterThan(20);

    await openWorkspace(page, {
      language: 'vue',
      entry,
      source: files[entry] ?? '',
      extraFiles: files,
      sdkTypes: OVERLAY_SDK,
    });

    for (const name of names) {
      await settle(page, name);
    }

    expect(await markers(page)).toEqual([]);
  });

  test('a plain HTML tag in a template is typed, and a wrong value is flagged', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vue',
      entry: 'App.vue',
      source: `<template>
  <input :maxlength="5" :ref="(element) => element?.toString()">
  <input :disabled="{ wrong: true }">
</template>`,
      sdkTypes: WIDGET_SDK,
    });

    expect(await diagnosticCodes(page, 'App.vue', 1)).toEqual(['2322']);
    expect(await diagnosticLines(page, 'App.vue')).toEqual([3]);
  });

  // Stoney, 2026-12-08: "i want to make vueuse available"
  test('a widget imports VueUse with its types, and a wrong argument is flagged', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vue',
      entry: 'App.vue',
      source: `<script setup lang="ts">
import { useIntervalFn, useNow } from '@vueuse/core';
const year: number = useNow().value.getFullYear();
useIntervalFn(() => year, 1000);
useIntervalFn('wrong', 1000);
</script>`,
      sdkTypes: WIDGET_SDK,
    });

    expect(await diagnosticCodes(page, 'App.vue', 1)).toEqual(['2345']);
    expect(await diagnosticLines(page, 'App.vue')).toEqual([5]);
  });

  // Stoney, 2026-12-04: "get a library for importing scripts from other scripts" — nothing goes untyped.
  test('a @lib import is typed from the library\'s own code, and a wrong argument is flagged', async ({ page }) => {
    await openWorkspace(page, {
      language: 'script',
      entry: 'index.ts',
      source: `import { greet } from '@lib/my-greetings';
import shout from '@lib/my-greetings';
const text: string = greet('chat');
greet(42);
shout(text);
import { nothing } from '@lib/unknown';`,
      sdkTypes: SCRIPT_TYPES,
      libraries: [{
        slug: 'my-greetings',
        entry: 'src/main.ts',
        files: {
          'src/main.ts': `import { prefix } from './words';
export function greet(name: string): string { return prefix + name; }
export default function shout(text: string): string { return text.toUpperCase(); }`,
          'src/words.ts': 'export const prefix = \'hello \';',
        },
      }],
    });

    await expect
      .poll(async () => (await markers(page, 'index.ts')).map((marker) => `${marker.line}:${marker.code}`).sort(), {
        timeout: LANGUAGE_SERVICE_TIMEOUT,
      })
      .toEqual(['4:2345', '6:2307']);
  });

  test('a widget\'s plain JavaScript is type checked and has the DOM', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vanilla-js',
      entry: 'index.js',
      source: `const count = 1;
count.toUpperCase();
document.title.toUpperCase();`,
      sdkTypes: 'declare const NomNomz: { reportError(message: string): void };',
    });

    // A number has no toUpperCase; a widget page does have a document.
    expect(await diagnosticCodes(page, 'index.js', 1)).toEqual(['2339']);
  });

  test('a vue script setup typo is flagged on its line of the vue file', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vue',
      entry: 'App.vue',
      source: `<script setup lang="ts">
import { ref } from 'vue';
const count = ref<number>(0);
count.valeu;
</script>

<template>
  <p>{{ count }}</p>
</template>`,
      sdkTypes: '',
    });

    const codes = await diagnosticCodes(page, 'App.vue', 1);

    // Property 'valeu' does not exist on Ref<number>: TS2339, or TS2551 when TypeScript suggests 'value'.
    codes.forEach((code) => expect(PROPERTY_CODES).toContain(code));
    expect(await diagnosticLines(page, 'App.vue')).toEqual([4]);
    expect(await problemFiles(page)).toEqual(['App.vue']);
  });

  test('a correct vue script setup has no problems', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vue',
      entry: 'App.vue',
      source: `<script setup lang="ts">
import { computed, ref } from 'vue';
const count = ref<number>(0);
const double = computed<number>(() => count.value * 2);
function bump(): void {
  count.value += 1;
}
</script>

<template>
  <button @click="bump">{{ count }} {{ double }}</button>
</template>`,
      sdkTypes: '',
    });

    await settle(page, 'App.vue');

    expect(await markers(page, 'App.vue')).toEqual([]);
  });

  test('typing NomNomz. inside a vue script setup lists the SDK members', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vue',
      entry: 'App.vue',
      source: `<script setup lang="ts">
NomNomz
</script>

<template>
  <p>x</p>
</template>`,
      sdkTypes: SCRIPT_SDK,
    });

    await settle(page, 'App.vue');
    await page.locator('[data-editor-host] .view-line', { hasText: 'NomNomz' }).first().click();
    await page.keyboard.press('End');
    await page.keyboard.type('.');
    await page.keyboard.press('Control+Space');

    const rows = page.locator('.suggest-widget .monaco-list-row');

    await expect(rows.first()).toBeVisible({ timeout: LANGUAGE_SERVICE_TIMEOUT });

    const labels = await rows.allInnerTexts();

    expect(labels.some((label) => label.includes('lastError'))).toBe(true);
    expect(labels.some((label) => label.includes('defineSettings'))).toBe(true);
  });

  test('a misspelled prop on a sibling component is flagged on its template line', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vue',
      entry: 'index.vue',
      source: `<script setup lang="ts">
import Banner from './components/Banner.vue';
</script>

<template>
  <Banner :whoo="'x'" />
</template>`,
      sdkTypes: '',
      extraFiles: {
        'components/Banner.vue': `<script setup lang="ts">
const props = defineProps<{ who: string }>();
</script>

<template>
  <p>{{ props.who }}</p>
</template>`,
      },
    });

    await settle(page, 'index.vue');

    await expect
      .poll(async () => (await markers(page, 'index.vue')).map((marker) => marker.line), {
        timeout: LANGUAGE_SERVICE_TIMEOUT,
      })
      .toContain(6);
  });

  test('go to definition on an imported component opens the sibling vue file', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vue',
      entry: 'index.vue',
      source: `<script setup lang="ts">
import Banner from './components/Banner.vue';
</script>

<template>
  <Banner who="x" />
</template>`,
      sdkTypes: '',
      extraFiles: {
        'components/Banner.vue': `<script setup lang="ts">
const props = defineProps<{ who: string }>();
</script>

<template>
  <p>{{ props.who }}</p>
</template>`,
      },
    });

    await settle(page, 'index.vue');

    await page.locator('[data-editor-host] .view-line', { hasText: '<Banner' }).first()
      .getByText('Banner').first().click();

    await page.keyboard.press('F12');

    const banner = page.locator('[data-editor-file]', { hasText: 'Banner.vue' });

    await expect(banner).toHaveAttribute('aria-current', 'page', { timeout: LANGUAGE_SERVICE_TIMEOUT });
  });

  test('a vue widget importing sibling components has no module errors', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vue',
      entry: 'index.vue',
      source: `<script setup lang="ts">
import { ref } from 'vue';
import GlitchLayer from './components/GlitchLayer.vue';
import StatusLine from './components/StatusLine.vue';
const active = ref<boolean>(true);
</script>

<template>
  <GlitchLayer :intensity="3" />
  <StatusLine v-if="active" label="ok" />
</template>`,
      sdkTypes: '',
      extraFiles: {
        'components/GlitchLayer.vue': `<script setup lang="ts">
const props = defineProps<{ intensity: number }>();
</script>

<template>
  <div class="glitch">{{ props.intensity }}</div>
</template>`,
        'components/StatusLine.vue': `<script setup lang="ts">
const props = defineProps<{ label: string }>();
</script>

<template>
  <p>{{ props.label }}</p>
</template>`,
      },
    });

    // Volar checks the file open in the editor, so each file is opened before it is read.
    for (const path of ['index.vue', 'components/GlitchLayer.vue', 'components/StatusLine.vue']) {
      // The file tree shows a nested file by its own name under its folder; its full path is the row's title.
      await page.locator(`[data-editor-file][title="${path}"]`).click();
      await settle(page, path);
      expect(await markers(page)).toEqual([]);
    }
  });

  test('a vue widget with many components, siblings and ts imports has no missing module error', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vue',
      entry: 'index.vue',
      source: MULTI_COMPONENT_INDEX,
      sdkTypes: '',
      extraFiles: MULTI_COMPONENT_WIDGET,
    });

    await expectNoMissingModule(page, 'index.vue');

    // What the owner sees after opening a component: its own markers and the problems list.
    await page.locator('[data-editor-file]', { hasText: 'Outer.vue' }).click();
    await expectNoMissingModule(page, 'components/Outer.vue');

    const index = page.locator('[data-editor-file]', { hasText: 'index.vue' });

    await index.click();
    await expect(index).toHaveAttribute('aria-current', 'page');
    await expectNoMissingModule(page, 'index.vue');
  });

  test('a vue import of a file that is not there still shows a missing module error', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vue',
      entry: 'index.vue',
      source: `<script setup lang="ts">
import Real from './components/Real.vue';
import Missing from './components/Mising.vue';
import { nope } from './helpers-missing';
</script>

<template><Real label="a" /></template>`,
      sdkTypes: '',
      extraFiles: { 'components/Real.vue': CHILD_COMPONENT },
    });

    await diagnosticCodes(page, 'index.vue', 2);
    const lines = (await markers(page, 'index.vue'))
      .filter((marker) => marker.code === MISSING_MODULE)
      .map((marker) => marker.line)
      .sort((a, b) => a - b);

    // Line 3 and line 4 are wrong paths; line 2 exists and stays clean.
    expect(lines).toEqual([3, 4]);
  });

  test('the notice shows only when the host says the SDK types did not load', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vanilla-js',
      entry: 'index.js',
      source: 'const a = 1;',
      sdkTypes: '',
      sdkTypesUnavailable: true,
    });

    await expect(page.locator('[data-sdk-types-notice]')).toBeVisible();

    await expect(page.locator('[data-sdk-types-notice]')).toContainText(
      'SDK types could not load. Type checking is off until you reopen this file.',
    );

    await openWorkspace(page, {
      language: 'vanilla-js',
      entry: 'index.js',
      source: 'const a = 1;',
      sdkTypes: '',
    });

    await expect(page.locator('[data-sdk-types-notice]')).toBeHidden();
  });

  // Stoney 2026-12-07, a screenshot: an empty text listed loose words of the file, such as 0.05s.
  test('an empty text does not list the loose words of the file', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vue',
      entry: 'App.vue',
      source: `<script setup lang="ts">
const key: string = '';
</script>

<template>
  <p class="looseword">x</p>
</template>`,
      sdkTypes: '',
    });

    await settle(page, 'App.vue');
    await page.locator('[data-editor-host] .view-line', { hasText: 'const key' }).first().click();
    await page.keyboard.press('End');
    await page.keyboard.press('ArrowLeft');
    await page.keyboard.press('ArrowLeft');
    await page.keyboard.press('Control+Space');

    const widget = page.locator('.suggest-widget.visible');

    await expect(widget).toContainText('No suggestions', { timeout: LANGUAGE_SERVICE_TIMEOUT });
  });

  // Stoney 2026-12-07: "the code opens with the collapse for functions and then after a second the chevron
  // dissapears". An & in an attribute made the Vue parser look for a page, which a worker does not have.
  test('a template with && keeps its type checks and the folds of the script', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vue',
      entry: 'App.vue',
      source: `<script setup lang="ts">
function greet(): string {
  return 'hi';
}
</script>

<template>
  <p v-if="greet() && missingName" title="Tom &amp; Jerry">{{ greet() }}</p>
</template>`,
      sdkTypes: '',
    });

    expect(await diagnosticCodes(page, 'App.vue', 1)).toEqual(['2339']);
    expect(await diagnosticLines(page, 'App.vue')).toEqual([8]);

    // The arrow of the function's own line.
    await expect(page.locator('[data-editor-host] .margin-view-overlays > div').nth(1)
      .locator('.codicon-folding-expanded')).toHaveCount(1);
  });

  // Stoney 2026-12-08: "lots of inputs mentioned on the left but no autocomplete to match it".
  for (const [name, entry, pause, keys] of [
    ['asked for after the comma', 'index.ts', 300, [',', ' ', 'Control+Space']],
    ['asked for after the comma in JavaScript', 'index.js', 300, [',', ' ', 'Control+Space']],
    ['asked for right after fast typing', 'index.ts', 0, [',', ' ', 'Control+Space']],
    ['asked for in the text before it, and again after the comma', 'index.ts', 300, [
      'ArrowLeft',
      'Control+Space',
      'ArrowRight',
      ',',
      ' ',
      'Control+Space',
    ]],
    ['typing the first letters of one', 'index.ts', 300, [',', ' ', 'p', 'r', 'o']],
  ] as const) {
    test(`the other inputs of an action are listed, ${name}`, async ({ page }) => {
      await openWorkspace(page, {
        language: entry === 'index.js'
          ? 'javascript'
          : 'typescript',
        entry,
        source: 'NomNomz.api.actions.invoke(\'playlist_add\', { playlist_id: \'\' });\n',
        sdkTypes: SCRIPT_SDK,
      });

      await settle(page, entry);
      await page.locator('[data-editor-host] .view-line').first().click();
      await page.keyboard.press('End');

      for (let i = 0; i < ' });'.length; i += 1) {
        await page.keyboard.press('ArrowLeft');
      }

      for (const key of keys) {
        await page.keyboard.press(key);
        await page.waitForTimeout(pause);
      }

      await expect(page.locator('.suggest-widget.visible .monaco-list-row', { hasText: 'provider' }))
        .toBeVisible({ timeout: LANGUAGE_SERVICE_TIMEOUT });
    });
  }

  // Stoney 2026-12-08: "pasting the end tag caused this madness..."
  test('a pasted closing tag changes nothing else in the file', async ({ page }) => {
    const source = `<script setup lang="ts">
const one = 1;
</script>

<template>
\t<div
\t\tid="a"
\t\tclass="b"
\t>
\t\t<p>
\t\t\t{{ one }}
\t\t
\t</div>
</template>
`;

    await openWorkspace(page, {
      language: 'vue',
      entry: 'index.vue',
      source,
      sdkTypes: '',
    });

    await settle(page, 'index.vue');

    await page.evaluate(() => {
      const editor = window.monaco.editor.getEditors()[0]!;

      editor.setPosition({ lineNumber: 12, column: 3 });
      editor.focus();
      editor.trigger('keyboard', 'paste', { text: '</p>' });
    });

    // A formatter answers after the paste, not with it.
    await page.waitForTimeout(SETTLE_MS);

    const text = await page.evaluate(() =>
      window.monaco.editor.getEditors()[0]?.getModel()?.getValue());

    expect(text).toBe(source.replace('\t\t\n\t</div>', '\t\t</p>\n\t</div>'));
  });

  // Stoney 2026-12-08: "also not getting any tab complete for this"
  for (const [entry, lineNumber, typed, written, source] of [
    ['index.vue', 2, 'template', '  <template></template>', '<template>\n  \n</template>\n'],
    ['index.vue', 2, 'p.row>b', '  <p class="row"><b></b></p>', '<template>\n  \n</template>\n'],
    ['index.vue', 3, 'm10', '  margin: 10px;', '<style>\n.a {\n  \n}\n</style>\n'],
    ['index.html', 2, 'template', '  <template></template>', '<body>\n  \n</body>\n'],
    ['style.css', 2, 'm10', '  margin: 10px;', '.a {\n  \n}\n'],
  ] as const) {
    test(`Tab after ${typed} in ${entry} writes it out`, async ({ page }) => {
      await openWorkspace(page, {
        language: 'vue',
        entry,
        source,
        sdkTypes: '',
      });

      await page.evaluate((line) => {
        const editor = window.monaco.editor.getEditors()[0]!;

        editor.setPosition({ lineNumber: line, column: 3 });
        editor.focus();
      }, lineNumber);

      await page.keyboard.type(typed, { delay: 40 });

      const chosen = page
        .locator('.suggest-widget.visible .monaco-list-row.focused')
        .filter({ hasText: typed });

      await expect(chosen).toBeVisible({ timeout: LANGUAGE_SERVICE_TIMEOUT });
      await page.keyboard.press('Tab');

      const writtenLine = () => page.evaluate((line) =>
        window.monaco.editor.getEditors()[0]?.getModel()?.getLineContent(line), lineNumber);

      await expect.poll(writtenLine).toBe(written);
    });
  }

  // Stoney 2026-12-08: "no auto complete", in a text that is not closed yet.
  for (const [typed, offered] of [
    ['import useWindow from \'./useW', 'useWindow'],
    ['import { useNow } from \'@vueuse/c', 'core'],
    ['import { useNo } from \'@vueuse/core\';', 'useNow'],
  ] as const) {
    test(`an import in a Vue file lists ${offered}`, async ({ page }) => {
      await openWorkspace(page, {
        language: 'vue',
        entry: 'index.vue',
        source: `<script setup lang="ts">
import { ref } from 'vue';

const delay = ref(0);
</script>

<template>
  <p>{{ delay }}</p>
</template>
`,
        sdkTypes: WIDGET_SDK,
        extraFiles: { 'useWindow.ts': 'export default function useWindow(): number {\n  return 1;\n}\n' },
      });

      await settle(page, 'index.vue');

      // Written in one go: Monaco closes a quote by itself while a key is typed.
      await page.evaluate((text) => {
        const editor = window.monaco.editor.getEditors()[0]!;
        const name = text.indexOf('useNo }');

        editor.executeEdits('test', [{ range: new window.monaco.Range(3, 1, 3, 1), text }]);

        editor.setPosition({
          lineNumber: 3,
          column: text.endsWith(';')
            ? name + 'useNo'.length + 1
            : text.length + 1,
        });

        editor.focus();
      }, typed);

      await page.keyboard.press('Control+Space');

      await expect(page.locator('.suggest-widget.visible .monaco-list-row', { hasText: offered }).first())
        .toBeVisible({ timeout: LANGUAGE_SERVICE_TIMEOUT });
    });
  }

  test('a template text lists the helpers the bot really has and flags an unknown one', async ({ page }) => {
    await page.route('**/api/v1/templates/helpers**', (route) =>
      route.fulfill({ json: {
        data: [{
          key: 'activity.chatters.count',
          descriptionKey: '',
          sample: '42',
        }],
      } }));

    await openWorkspace(page, {
      language: 'vue',
      entry: 'App.vue',
      source: `<script setup lang="ts">
void NomNomz.template.render('{activity.chatters.}');
void NomNomz.template.render('{activity.chatters.count} {mine}', { mine: 'x' });
</script>`,
      sdkTypes: WIDGET_SDK,
    });

    await expect
      .poll(async () => (await markers(page, 'App.vue')).map((marker) => marker.line), {
        timeout: LANGUAGE_SERVICE_TIMEOUT,
      })
      .toEqual([2]);

    await page.locator('[data-editor-host] .view-line', { hasText: 'chatters.}' }).first().click();
    await page.keyboard.press('End');
    await page.keyboard.press('ArrowLeft');
    await page.keyboard.press('ArrowLeft');
    await page.keyboard.press('ArrowLeft');
    await page.keyboard.press('ArrowLeft');
    await page.keyboard.press('Control+Space');
    await expect(page.locator('.suggest-widget.visible')).toContainText('{activity.chatters.count}');
    await page.keyboard.press('Enter');

    await expect(page.locator('[data-editor-host] .view-lines'))
      .toContainText('render(\'{activity.chatters.count}\');');
  });

  test('a command script flags a variable the command never sets', async ({ page }) => {
    await openWorkspace(page, {
      language: 'script',
      entry: 'index.ts',
      source: `bot.getVar('user.name');
bot.getVar('typo');
bot.getVar('typo', true);
bot.getVar('args.2');`,
      sdkTypes: SCRIPT_SDK,
    });

    const codes = await diagnosticCodes(page, 'index.ts', 1);

    // Only the unknown key is an error: a key the command sets, a key read with the dynamic flag, and a
    // positional argument all type-check.
    expect(codes).toHaveLength(1);
    expect(await diagnosticLines(page, 'index.ts')).toEqual([2]);
  });

  test('a script\'s action invoke needs a real action type and its required params', async ({ page }) => {
    await openWorkspace(page, {
      language: 'script',
      entry: 'index.ts',
      source: `NomNomz.api.actions.invoke('obs_switch_scene', { scene: 'Main' });
NomNomz.api.actions.invoke('obs_switch_scene', {});
NomNomz.api.actions.invoke('obs_swich_scene', { scene: 'Main' });
NomNomz.api.actions.invoke('music_next');`,
      sdkTypes: SCRIPT_SDK,
    });

    await diagnosticCodes(page, 'index.ts', 2);

    // A missing required param and an unknown action type are errors; a full call and a call to an
    // action without required params type-check.
    expect(await diagnosticLines(page, 'index.ts')).toEqual([2, 3]);
  });

  test('a widget\'s action invoke needs a real action type and its required params', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vanilla-js',
      entry: 'index.js',
      source: `NomNomz.actions.invoke('obs_switch_scene', { scene: 'Main' });
NomNomz.actions.invoke('obs_switch_scene', {});
NomNomz.actions.invoke('obs_swich_scene', { scene: 'Main' });
NomNomz.actions.invoke('music_next');`,
      sdkTypes: WIDGET_SDK,
    });

    await diagnosticCodes(page, 'index.js', 2);

    expect(await diagnosticLines(page, 'index.js')).toEqual([2, 3]);
  });

  // Owner 2026-12-06, "i thought i said nothing untyped": window.NomNomz was `any`, so no mistake on it was caught.
  test('the widget SDK read through window is typed, not any', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vanilla-js',
      entry: 'index.js',
      source: `window.NomNomz.actions.invoke('music_next');
window.NomNomz.actions.invok('music_next');
console.log(window.WIDGET_EVENT_SUBSCRIPTIONS.length);
console.log(window.WIDGET_EVENT_SUBSCRIPTIONS.lenght);`,
      sdkTypes: WIDGET_SDK,
    });

    const codes = await diagnosticCodes(page, 'index.js', 2);

    codes.forEach((code) => expect(PROPERTY_CODES).toContain(code));
    expect(await diagnosticLines(page, 'index.js')).toEqual([2, 4]);
  });

  test('Control+Shift+O lists the functions of the file', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vanilla-js',
      entry: 'index.js',
      source: 'function hello() {\n  return 1;\n}\nhello();\n',
      sdkTypes: WIDGET_SDK,
    });

    await page.locator('[data-editor-host] .view-line').first().click();

    const list = page.locator('.quick-input-widget');

    // The type checker starts after the code is on screen.
    await expect(async () => {
      await page.keyboard.press('Control+Shift+O');
      await expect(list).toBeVisible({ timeout: 500 });
    }).toPass({ timeout: LANGUAGE_SERVICE_TIMEOUT });

    await expect(list.locator('.monaco-list-row', { hasText: 'hello' })).toBeVisible();
  });

  test('a widget event handler flags a misspelled payload field', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vanilla-js',
      entry: 'index.js',
      source: `NomNomz.on('follow', d => console.log(d.displayName));
NomNomz.on('follow', d => console.log(d.displayNme));
NomNomz.on('custom.heartrate', d => console.log(d.fields.bpm));
NomNomz.on('custom.heartrate', d => console.log(d.feilds));`,
      sdkTypes: WIDGET_SDK,
    });

    const codes = await diagnosticCodes(page, 'index.js', 2);

    // Property 'displayNme' / 'feilds' does not exist: TS2339, or TS2551 when TypeScript also suggests the
    // real name. The correctly spelled fields type-check.
    codes.forEach((code) => expect(PROPERTY_CODES).toContain(code));
    expect(await diagnosticLines(page, 'index.js')).toEqual([2, 4]);
  });

  test('a widget script reading a misspelled setting is an error', async ({ page }) => {
    await openWorkspace(page, {
      language: 'vanilla-js',
      entry: 'index.js',
      source: `console.log(NomNomz.settings.${WIDGET_SETTING_KEY});
console.log(NomNomz.settings.${WIDGET_SETTING_KEY}Typo);`,
      sdkTypes: WIDGET_SDK,
    });

    const codes = await diagnosticCodes(page, 'index.js', 1);

    // The real setting type-checks; the misspelled one does not exist on NnzWidgetSettings.
    codes.forEach((code) => expect(PROPERTY_CODES).toContain(code));
    expect(await diagnosticLines(page, 'index.js')).toEqual([2]);
  });
});
