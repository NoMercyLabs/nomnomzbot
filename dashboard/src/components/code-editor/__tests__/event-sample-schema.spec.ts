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
import { sampleSchemaOf } from '../fire/event-sample-schema';

describe('the check on the data of a fired event', () => {
  it('refuses a field a built-in event does not have', () => {
    expect(sampleSchemaOf({ viewers: 3 }, true)).toEqual({
      type: 'object',
      properties: { viewers: { type: 'number' } },
      additionalProperties: false,
    });
  });

  // Stoney 2026-12-07, a screenshot: "Property holder is not allowed." on his own feather.show event.
  it('takes every field of an event the streamer\'s own script sends', () => {
    expect(sampleSchemaOf({}, false)).toEqual({ type: 'object' });
  });
});
