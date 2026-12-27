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

import { readdirSync } from 'node:fs';
import { extname, resolve } from 'node:path';

import { describe, expect, it } from 'vitest';

// Everything in public/ is readable by anyone without sign-in, in the built app and on the dev server. Design
// mockups with real viewers' names and chat once sat there (2026-12-14).
const MEDIA = ['.ico', '.png', '.svg', '.webm', '.webp', '.md'];
// The one script that must run before the bundle, so the page is painted in the chosen theme. It holds no data.
const FIRST_PAINT = 'first-paint.js';

function isPage(file: string): boolean {
  return file !== FIRST_PAINT && extname(file) !== '' && !MEDIA.includes(extname(file));
}

describe('the public folder', () => {
  it('holds images, videos and their credits only, never a page, another script or data', () => {
    const folder = resolve(process.cwd(), 'public');
    const entries = readdirSync(folder, { recursive: true, withFileTypes: true });
    const files = entries.filter((entry) => entry.isFile()).map((entry) => entry.name);

    expect(files.length).toBeGreaterThan(0);
    expect(files.filter(isPage)).toEqual([]);
  });

  it('names a mockup page, its script and its data', () => {
    const planted = ['index.html', 'people-data.js', 'people.json', 'logo.svg'];

    expect(planted.filter(isPage)).toEqual(['index.html', 'people-data.js', 'people.json']);
  });
});
