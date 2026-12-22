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

import { pointerPath } from '../pointerPath';

const note = {
  x: 0,
  y: 0,
  width: 100,
  height: 40,
};

describe('the drawn arrow', () => {
  it('leaves the box at the edge that faces the target and ends on the target', () => {
    // The target lies straight to the right: the line starts on the right edge, at the box's middle height.
    const shape = pointerPath(note, {
      x: 300,
      y: 20,
      width: 0,
      height: 0,
    }, 0);

    expect(shape?.line).toBe('M 100.0 20.0 Q 200.0 20.0 300.0 20.0');
  });

  it('leaves through the bottom edge for a target below the box', () => {
    const shape = pointerPath(note, {
      x: 50,
      y: 220,
      width: 0,
      height: 0,
    }, 0);

    expect(shape?.line).toBe('M 50.0 40.0 Q 50.0 130.0 50.0 220.0');
  });

  it('bows to the side by its bend, as a share of its length', () => {
    // 200 px to the right with a bend of 0.25: the middle is pushed 50 px down, to the right of the travel.
    const shape = pointerPath(note, {
      x: 300,
      y: 20,
      width: 0,
      height: 0,
    }, 0.25);

    expect(shape?.line).toBe('M 100.0 20.0 Q 200.0 70.0 300.0 20.0');
  });

  it('opens its head back along the way it arrived, with both strokes meeting on the target', () => {
    const shape = pointerPath(note, {
      x: 300,
      y: 20,
      width: 0,
      height: 0,
    }, 0);
    const [first, tip, second] = (shape?.head ?? '').replace('M ', '').split(' L ');

    expect(tip).toBe('300.0 20.0');
    // Both wings lie left of the tip, one above the line and one below it.
    expect(first?.split(' ').map(Number)).toEqual([286, 12.3]);
    expect(second?.split(' ').map(Number)).toEqual([286, 27.7]);
  });

  it('draws nothing when the target lies inside the box', () => {
    expect(pointerPath(note, {
      x: 40,
      y: 10,
      width: 0,
      height: 0,
    })).toBeUndefined();

    expect(pointerPath(note, {
      x: 50,
      y: 20,
      width: 0,
      height: 0,
    })).toBeUndefined();
  });

  // Stoney, 2026-12-22: "this arrow is really bad". It left a line of code in its middle and ended inside the form
  // row, over the row's own value.
  describe('between two boxes that lie side by side', () => {
    const row = {
      x: 400,
      y: 100,
      width: 300,
      height: 50,
    };

    it('leaves the first box in the middle of the side that faces the other, clear of its edge', () => {
      const shape = pointerPath(note, row, 0, 'sides');

      expect(shape?.line.startsWith('M 108.0 20.0 ')).toBe(true);
    });

    it('ends in front of the other box, at the middle of its facing side, never inside it', () => {
      const shape = pointerPath(note, row, 0, 'sides');

      expect(shape?.line.endsWith(' 392.0 125.0')).toBe(true);
    });

    it('runs the other way when the target lies to the left', () => {
      const shape = pointerPath(row, note, 0, 'sides');

      expect(shape?.line.startsWith('M 392.0 125.0 ')).toBe(true);
      expect(shape?.line.endsWith(' 108.0 20.0')).toBe(true);
    });

    it('draws nothing when the two boxes overlap sideways', () => {
      expect(pointerPath(note, { ...row, x: 90 }, 0, 'sides')).toBeUndefined();
    });
  });
});
