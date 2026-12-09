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

// Stoney 2026-12-09: the drop game's preview said "the theme pack "seedlingdrop" did not load".
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

import { expect, test, type Page } from '@playwright/test';
import type { EditorFiles } from '@/composables/useEditorBridge';
import { serveLikeTheBot, widgetFrame } from './preview-frame';

const PAGE_URL = '/e2e/fixtures/code-editor-window.html';
const BUILD_TIMEOUT = { timeout: 60_000 } as const;
const WIDGETS = fileURLToPath(
  new URL('../../server/src/NomNomzBot.Infrastructure/Content/Widgets/', import.meta.url),
);

const PACK_READER = `<p id="out">waiting</p>
<script>
NomNomz.data.dropPack('seedlingdrop').then(async (pack) => {
  const art = await NomNomz.data.dropArt(new URL('seed.svg', pack.url).href);
  document.getElementById('out').textContent = pack.manifest.id + ' ' + art.includes('<svg');
});
</script>`;

test.describe.configure({ timeout: 90_000 });

test.beforeEach(async ({ page }) => {
  await serveLikeTheBot(page, PAGE_URL);

  // As OverlayDropPackController serves them.
  await page.route('**/overlay/drop-packs/**', (route) => {
    const path = new URL(route.request().url()).pathname.replace('/overlay/drop-packs/', '');

    return route.fulfill({
      path: `${WIDGETS}DropPacks/${path}`,
      headers: { 'Access-Control-Allow-Origin': '*' },
    });
  });
});

async function open(page: Page, entry: string, files: EditorFiles): Promise<void> {
  await page.goto(PAGE_URL);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((next) => window.prepareWindow(next), {
    title: 'Drop game',
    files,
    entry,
    language: entry.endsWith('.vue')
      ? 'vue'
      : 'vanilla-js',
    widget: {
      id: 'w-1',
      name: 'Drop game',
      settings: { gameType: 'seedlingdrop' },
    },
  });

  await page.locator('#opener').click();
}

test.describe('Code editor preview of a drop game', () => {
  test('a widget reads the real theme pack and its art', async ({ page }) => {
    await open(page, 'index.html', { 'index.html': PACK_READER });

    await expect(widgetFrame(page).locator('#out')).toHaveText('seedlingdrop true', BUILD_TIMEOUT);
  });

  test('the Coding Garden drop game loads its art without an error', async ({ page }) => {
    const art = page.waitForResponse('**/overlay/drop-packs/seedlingdrop/seedling.svg', BUILD_TIMEOUT);

    await open(page, 'index.vue', { 'index.vue': readFileSync(`${WIDGETS}Assets/drop_game.vue`, 'utf8') });
    await (await art).finished();

    await expect(page.locator('[data-preview-log-row][data-kind="error"]')).toHaveCount(0);
    await expect(page.locator('[data-preview-error]')).toBeHidden();
  });
});
