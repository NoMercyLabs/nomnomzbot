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

describe('the "not connected to the bot" hint', () => {
  it.each([
    ['en', en, 'is open in OBS'],
    ['nl', nl, 'staat open in OBS'],
  ])('does not claim that a source exists in OBS (%s)', (_, messages, claim) => {
    expect(messages.dashboard.overlays.setup.strandedHint).not.toContain(claim);
  });
});
