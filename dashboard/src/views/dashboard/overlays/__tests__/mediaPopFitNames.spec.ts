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

import en from '@/i18n/schema/en.json';
import nl from '@/i18n/schema/nl.json';

describe('Media Pop fit names', () => {
  it.each([
    ['en', en],
    ['nl', nl],
  ])('the step option and the widget default use the same words (%s)', (_, messages) => {
    const widget = messages.widget.media_pop.defaultFit.option;
    const step = messages.pipelineOption;

    expect(widget).toEqual({
      contain: step.contain,
      cover: step.cover,
      fill: step.fill,
    });
  });
});
