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

import { describe, expect, it } from 'vitest';

// The editor shows a channel only its own OBS setup: no streamer's scene collection ships inside the product.
const REAL_STREAMERS = /kitte|aaoa|jakob|stoney_eagle/i;

const product = import.meta.glob(
  ['../**/*.{ts,vue,json}', '!../__tests__/**'],
  {
    query: '?raw',
    import: 'default',
    eager: true,
  },
) as Record<string, string>;

describe('the visual editor ships no real streamer setup', () => {
  it('has no bundled scene collection file', () => {
    const collections = Object.keys(product).filter((path) => path.includes('/fixtures/'));

    expect(collections).toEqual([]);
  });

  it('names no real streamer in its code, words or comments', () => {
    const named = Object.entries(product)
      .filter(([, text]) => REAL_STREAMERS.test(text))
      .map(([path]) => path);

    expect(named).toEqual([]);
  });
});
