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

import en from '../i18n/en.json';
import nl from '../i18n/nl.json';

describe('the new overlay key dialog', () => {
  it.each([
    ['en', en, 'voice listener link'],
    ['nl', nl, 'luisterlink'],
  ])('names the voice listener link, which stops too (%s)', (_, messages, link) => {
    const words = messages.dashboard.overlays.overlayKey;

    expect(words.stops).toContain(link);
    expect(words.recopy).toContain(link);
    expect(words.done).toContain(link);
  });
});
