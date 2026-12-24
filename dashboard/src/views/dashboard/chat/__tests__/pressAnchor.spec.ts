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

import { pressAnchor } from '../pressAnchor';

function spotOf(top: number, bottom: number, clientY: number) {
  const { side, reference } = pressAnchor({ top, bottom }, { clientX: 120, clientY });
  const spot = reference.getBoundingClientRect();

  return {
    side,
    left: spot.left,
    top: spot.top,
    bottom: spot.bottom,
  };
}

describe('where the menu of a pressed line opens', () => {
  it('opens below a press near the top of the window, and above one near the bottom', () => {
    const low = window.innerHeight - 60;

    expect(spotOf(40, 80, 60).side).toBe('bottom');
    expect(spotOf(low - 20, low + 20, low).side).toBe('top');
  });

  it('keeps clear of the whole row when the row ends near the finger', () => {
    expect(spotOf(100, 150, 110)).toMatchObject({
      left: 120,
      top: 82,
      bottom: 150,
    });
  });

  it('stays near the finger on a very tall message', () => {
    expect(spotOf(0, 600, 300)).toMatchObject({ top: 244, bottom: 356 });
  });

  it('never lies under the finger on a low row', () => {
    expect(spotOf(100, 124, 112)).toMatchObject({ top: 84, bottom: 140 });
  });
});
