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

describe('the master volume text', () => {
  it.each([
    ['en', en, 'The loudness of the sound clips and the voice.'],
    ['nl', nl, 'Hoe luid de geluidsclips en de stem klinken.'],
  ])('names only what the value scales (%s)', (_, messages, text) => {
    expect(messages.dashboard.overlays.audioMix.master.description).toBe(text);
  });
});
