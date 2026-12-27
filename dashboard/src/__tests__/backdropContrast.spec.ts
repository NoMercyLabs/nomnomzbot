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

import { BACKDROPS, unreadableShare } from '../../scripts/lib/backdropContrast.mjs';

// The verdict of the overlay backdrop check, on a one-pixel "text".
const box = {
  left: 0,
  top: 0,
  right: 1,
  bottom: 1,
};

function pixel(red: number, green: number, blue: number, alpha = 255): Uint8Array {
  return new Uint8Array([red, green, blue, alpha]);
}

const nothing = pixel(0, 0, 0, 0);
const probes = {
  black: pixel(0, 0, 0),
  white: pixel(255, 255, 255),
};

describe('unreadableShare', () => {
  it('fails white text with no surface on a light backdrop', () => {
    const shots = {
      ...probes,
      shown: pixel(255, 255, 255),
      hidden: nothing,
    };

    expect(unreadableShare(shots, 1, box, BACKDROPS.light)).toBe(1);
  });

  it('passes dark text on its own white card', () => {
    const shots = {
      ...probes,
      shown: pixel(18, 18, 18),
      hidden: pixel(255, 255, 255),
    };

    expect(unreadableShare(shots, 1, box, BACKDROPS.light)).toBe(0);
  });

  it('skips a glyph that no text color can fill', () => {
    const emoji = pixel(250, 200, 40);
    const shots = {
      shown: emoji,
      hidden: emoji,
      black: emoji,
      white: emoji,
    };

    expect(unreadableShare(shots, 1, box, BACKDROPS.busy)).toBeNull();
  });
});
