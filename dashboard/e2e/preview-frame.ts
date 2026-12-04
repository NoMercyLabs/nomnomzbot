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

import { fileURLToPath } from 'node:url';
import type { FrameLocator, Page } from '@playwright/test';

// The bot serves the preview frame page under /editor; the dev server passes /editor to a bot that is not
// running in these tests, so the test serves the bot's own files, with the bot's editor policy.
const EDITOR_ASSETS = fileURLToPath(new URL('../../server/src/NomNomzBot.Api/Assets/editor/', import.meta.url));

// The editor policy of SecurityHeadersMiddleware.EditorContentSecurityPolicy, so a document that the live
// policy would block fails here too.
const EDITOR_POLICY = [
  'default-src \'self\'',
  'script-src \'self\' \'unsafe-inline\' \'unsafe-eval\' \'wasm-unsafe-eval\' https://esm.sh https://cdn.jsdelivr.net',
  'style-src \'self\' \'unsafe-inline\' https://cdn.jsdelivr.net',
  'img-src \'self\' https: data: blob:',
  'media-src \'self\' https: blob: data:',
  'font-src \'self\' https: data:',
  'connect-src \'self\' https: wss: ws:',
  'worker-src \'self\' blob:',
  'base-uri \'self\'; object-src \'none\'; frame-ancestors \'self\'',
].join('; ');

// SecurityHeadersMiddleware.DashboardContentSecurityPolicy: every dashboard page carries it on the deployed bot.
const DASHBOARD_POLICY = [
  'default-src \'self\'',
  'script-src \'self\' \'unsafe-eval\' \'wasm-unsafe-eval\' https://esm.sh https://cdn.jsdelivr.net',
  'style-src \'self\' \'unsafe-inline\' https://cdn.jsdelivr.net',
  'img-src \'self\' https: data: blob:',
  'media-src \'self\' https: blob: data:',
  'font-src \'self\' https: data:',
  'connect-src \'self\' https: wss: ws:',
  'worker-src \'self\' blob:',
  'base-uri \'self\'; object-src \'none\'; frame-ancestors \'self\'',
].join('; ');

// The widget itself: the bot's frame page shows the document in an inner srcdoc frame.
export function widgetFrame(page: Page): FrameLocator {
  return page.frameLocator('[data-preview-frame]').frameLocator('iframe');
}

// The test page gets the dashboard's policy and the frame page the editor's, as the deployed bot serves them.
export async function serveLikeTheBot(page: Page, pageUrl: string): Promise<void> {
  await page.route(`**${pageUrl}*`, async (route) => {
    const response = await route.fetch();

    return route.fulfill({
      response,
      headers: { ...response.headers(), 'content-security-policy': DASHBOARD_POLICY },
    });
  });

  await page.route('**/editor/preview-frame.*', (route) => {
    const name = new URL(route.request().url()).pathname.split('/').pop() ?? '';

    return route.fulfill({
      path: `${EDITOR_ASSETS}${name}`,
      headers: { 'Content-Security-Policy': EDITOR_POLICY },
    });
  });
}
