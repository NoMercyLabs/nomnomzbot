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

// Files from the computer become project files: dropped on the tree or picked with the button. A picture is
// imported by the code and shows in the preview.
import { expect, test, type Page } from '@playwright/test';
import { serveLikeTheBot, widgetFrame } from './preview-frame';

const PAGE_URL = '/e2e/fixtures/code-editor-window.html';
const LINK = '/api/v1/assets/file/01234567-89ab-cdef-0123-456789abcdef/qr-1';
const POINTER = `nnz-asset:${LINK}\n`;
const BUILD_TIMEOUT = { timeout: 60_000 } as const;
const PIXEL = '<svg xmlns="http://www.w3.org/2000/svg" width="40" height="40"><rect width="40" height="40"/></svg>';

const APP = [
  '<script setup lang="ts">',
  'import qr from \'./assets/qr.png\';',
  '</script>',
  '<template><img id="qr" :src="qr"></template>',
].join('\n');

test.use({ headless: true });
test.describe.configure({ timeout: 90_000 });

const VUE_PROJECT = {
  files: { 'App.vue': APP, 'assets/notes.json': '{}' },
  entry: 'App.vue',
  language: 'vue',
};

const HTML_PROJECT = {
  files: {
    'index.html': '<!doctype html><html><head></head><body><img id="qr"><script>' +
      'document.getElementById("qr").src = NomNomz.asset("assets/qr.png");</script></body></html>',
    'assets/notes.json': '{}',
  },
  entry: 'index.html',
  language: 'vanilla',
};

async function openWindow(page: Page, mediaLink?: string, project = VUE_PROJECT): Promise<void> {
  await page.route('**/api/v1/assets/file/**', (route) =>
    route.fulfill({ contentType: 'image/svg+xml', body: PIXEL }));

  await serveLikeTheBot(page, PAGE_URL);
  await page.goto(PAGE_URL);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((payload) => window.prepareWindow(payload), {
    title: 'Crash screen',
    ...project,
    widget: {
      id: 'w-1',
      name: 'Crash screen',
      settings: {},
    },
    ...(mediaLink
      ? { mediaLink }
      : {}),
  });

  await page.locator('#opener').click();
  await expect(page.locator('[data-editor-host] .view-line').first()).toBeVisible();
}

async function drop(page: Page, target: string, name: string, text = 'x'): Promise<void> {
  const dataTransfer = await page.evaluateHandle(([fileName, content]) => {
    const transfer = new DataTransfer();

    transfer.items.add(new File([content!], fileName!));

    return transfer;
  }, [name, text]);

  await page.dispatchEvent(target, 'dragover', { dataTransfer });
  await page.dispatchEvent(target, 'drop', { dataTransfer });
}

const file = (page: Page, path: string) => page.locator(`[data-editor-file][title="${path}"]`);

async function savedFiles(page: Page): Promise<Record<string, string>> {
  const before = await page.evaluate(() => window.savedFiles.length);

  await page.locator('[data-editor-save]').click();
  await expect.poll(() => page.evaluate(() => window.savedFiles.length)).toBe(before + 1);

  return page.evaluate(() => window.savedFiles.at(-1) ?? {});
}

test.describe('Code editor add files', () => {
  test('a picture dropped on a folder opens, is imported by the code and is saved as a link', async ({ page }) => {
    await openWindow(page, `${LINK}?v=1`);
    await drop(page, '[data-editor-folder][title="assets"]', 'qr.png');

    await expect(file(page, 'assets/qr.png')).toHaveAttribute('aria-current', 'page');
    await expect(page.locator('[data-media-view] img')).toHaveAttribute('src', LINK);
    await expect(page.locator('[data-editor-host]')).toBeHidden();
    await expect(widgetFrame(page).locator('#qr')).toHaveAttribute('src', LINK, BUILD_TIMEOUT);

    await expect.poll(() => widgetFrame(page).locator('#qr').evaluate((image) =>
      (image as HTMLImageElement).naturalWidth)).toBe(40);

    expect((await savedFiles(page))['assets/qr.png']).toBe(POINTER);

    await file(page, 'App.vue').click();
    await expect(page.locator('[data-editor-host]')).toBeVisible();
    await expect(page.locator('[data-media-view]')).toHaveCount(0);
  });

  test('a plain HTML widget reads a dropped picture with NomNomz.asset', async ({ page }) => {
    await openWindow(page, LINK, HTML_PROJECT);
    await drop(page, '[data-editor-folder][title="assets"]', 'qr.png');
    await expect(widgetFrame(page).locator('#qr')).toHaveAttribute('src', LINK, BUILD_TIMEOUT);

    await expect.poll(() => widgetFrame(page).locator('#qr').evaluate((image) =>
      (image as HTMLImageElement).naturalWidth)).toBe(40);

    expect((await savedFiles(page))['assets/qr.png']).toBe(POINTER);
  });

  test('a plain HTML widget imports a dropped picture and a project script', async ({ page }) => {
    await openWindow(page, LINK, {
      files: {
        'index.html': '<!doctype html><html><head></head><body><img id="qr"><script type="module">\n' +
          'import { show } from "./show.js";\nimport qr from "./assets/qr.png";\nshow(qr);</script></body></html>',
        'show.js': 'export const show = (link) => { document.getElementById("qr").src = link; };',
        'assets/notes.json': '{}',
      },
      entry: 'index.html',
      language: 'vanilla',
    });

    await drop(page, '[data-editor-folder][title="assets"]', 'qr.png');
    await expect(widgetFrame(page).locator('#qr')).toHaveAttribute('src', LINK, BUILD_TIMEOUT);
  });

  test('a path set by a script or written as text finds the project file', async ({ page }) => {
    await openWindow(page, LINK, {
      files: {
        'index.html': '<img id="property"><img id="attribute"><div id="style"></div><div id="text"></div><script>\n' +
          'document.getElementById("property").src = "assets/qr.png";\n' +
          'document.getElementById("attribute").setAttribute("src", "./assets/qr.png");\n' +
          'document.getElementById("style").style.backgroundImage = "url(assets/qr.png)";\n' +
          'document.getElementById("text").innerHTML = "<img id=inner src=assets/qr.png>' +
          '<i id=innerStyle style=background:url(assets/qr.png)></i>";\n' +
          'document.getElementById("text").title = new Audio("assets/qr.png").getAttribute("src");</script>',
        'assets/notes.json': '{}',
      },
      entry: 'index.html',
      language: 'vanilla',
    });

    await drop(page, '[data-editor-folder][title="assets"]', 'qr.png');

    const widget = widgetFrame(page);

    await expect(widget.locator('#property')).toHaveAttribute('src', LINK, BUILD_TIMEOUT);
    await expect(widget.locator('#attribute')).toHaveAttribute('src', LINK);
    await expect(widget.locator('#style')).toHaveAttribute('style', new RegExp(LINK));
    await expect(widget.locator('#inner')).toHaveAttribute('src', LINK);
    await expect(widget.locator('#innerStyle')).toHaveAttribute('style', new RegExp(LINK));
    await expect(widget.locator('#text')).toHaveAttribute('title', LINK);
  });

  test('a plain HTML widget cannot load code from an outside address', async ({ page }) => {
    await openWindow(page, LINK, {
      files: { 'index.html': '<p>x</p>\n<script src="https://a.test/a.js"></script>', 'assets/notes.json': '{}' },
      entry: 'index.html',
      language: 'vanilla',
    });

    await expect(page.getByText('https://a.test/a.js cannot be used: a widget can only use its own files.').first())
      .toBeVisible(BUILD_TIMEOUT);
  });

  test('a file dropped on the empty room lands in the project itself, one on a file row in its folder', async ({ page }) => {
    await openWindow(page, LINK);
    await drop(page, '[data-editor-files]', 'helper.ts', 'export const two = 2;');
    await expect(file(page, 'helper.ts')).toBeVisible();
    await drop(page, '[data-editor-file][title="assets/notes.json"]', 'ding.mp3');
    await expect(page.locator('[data-media-view] audio')).toHaveAttribute('src', LINK);

    const saved = await savedFiles(page);

    // The save adds the last line break: Strict rules are on.
    expect(saved['helper.ts']).toBe('export const two = 2;\n');
    expect(saved['assets/ding.mp3']).toBe(POINTER);
  });

  test('a taken path asks first, and only Replace changes the file', async ({ page }) => {
    await openWindow(page, LINK);
    await drop(page, '[data-editor-folder][title="assets"]', 'notes.json', '{"a":1}');
    await page.getByRole('alertdialog').getByRole('button', { name: 'Cancel' }).click();
    expect((await savedFiles(page))['assets/notes.json']).toBe('{}');

    await drop(page, '[data-editor-folder][title="assets"]', 'notes.json', '{"a":1}');
    await page.getByRole('alertdialog').getByRole('button', { name: 'Replace' }).click();
    await expect(page.getByRole('alertdialog')).toHaveCount(0);
    expect((await savedFiles(page))['assets/notes.json']).toBe('{"a":1}');
  });

  test('the button adds a picture to assets', async ({ page }) => {
    await openWindow(page, LINK);

    await page.locator('[data-editor-file-picker]').setInputFiles({
      name: 'qr.png',
      mimeType: 'image/png',
      buffer: Buffer.from('x'),
    });

    await expect(file(page, 'assets/qr.png')).toBeVisible();
  });

  test('a file that cannot be used is named with the reason and not added', async ({ page }) => {
    await openWindow(page);

    // Monaco keeps alerts of its own on the page.
    const alert = page.getByRole('navigation', { name: 'Explorer' }).getByRole('alert');

    await drop(page, '[data-editor-files]', 'qr.png');
    await expect(alert).toHaveText('qr.png: You cannot add pictures, sounds and fonts here.');
    await drop(page, '[data-editor-files]', 'setup.exe');
    await expect(alert).toHaveText('setup.exe: This kind of file cannot be used.');
    await expect(page.locator('[data-editor-file]')).toHaveCount(2);
  });
});
