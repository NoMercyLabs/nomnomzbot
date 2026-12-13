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

import { HANDLES, MIN_SIZE, resizeBox, snapResize } from '../components/resize';
import { NO_PADDING, type Box, type SnapItem } from '../components/snap';

// A 16:9 widget at 100,100.
const start = {
  x: 100,
  y: 100,
  width: 400,
  height: 225,
} as const satisfies Box;

const neighbor = { box: {
  x: 700,
  y: 600,
  width: 300,
  height: 200,
}, padding: NO_PADDING } as const satisfies SnapItem;

describe('resizeBox', () => {
  it('has a handle on every corner and every edge', () => {
    expect([...HANDLES].sort()).toEqual(['e', 'n', 'ne', 'nw', 's', 'se', 'sw', 'w']);
  });

  it('keeps the aspect ratio on a corner by default', () => {
    const box = resizeBox(start, 'se', 400, 10, true);

    expect(box).toEqual({
      x: 100,
      y: 100,
      width: 800,
      height: 450,
    });
  });

  it('frees the aspect ratio when asked (Shift)', () => {
    const box = resizeBox(start, 'se', 400, 10, false);

    expect(box).toEqual({
      x: 100,
      y: 100,
      width: 800,
      height: 235,
    });
  });

  it('moves the top-left corner and keeps the bottom-right in place', () => {
    const box = resizeBox(start, 'nw', 200, 0, true);

    expect(box.x + box.width).toBe(500);
    expect(box.y + box.height).toBe(325);
    expect(box.width).toBe(200);
    expect(box.height).toBe(113);
  });

  it('changes only one side on an edge, whatever the aspect setting', () => {
    expect(resizeBox(start, 'e', 50, 999, true)).toEqual({ ...start, width: 450 });

    expect(resizeBox(start, 'n', 999, 25, true)).toEqual({
      ...start,
      y: 125,
      height: 200,
    });
  });

  it('never goes below the minimum size, and stays anchored on the opposite side', () => {
    const edge = resizeBox(start, 'w', 1000, 0, false);

    expect(edge.width).toBe(MIN_SIZE);
    expect(edge.x + edge.width).toBe(500);

    const corner = resizeBox(start, 'se', -1000, -1000, false);

    expect(corner.width).toBe(MIN_SIZE);
    expect(corner.height).toBe(MIN_SIZE);
  });

  it('keeps the ratio at the minimum size on a locked corner', () => {
    const corner = resizeBox(start, 'se', -1000, -1000, true);

    expect(corner.height).toBe(MIN_SIZE);
    expect(corner.width).toBe(Math.round(MIN_SIZE * 400 / 225));
  });
});

describe('snapResize', () => {
  it('snaps a dragged right edge to a neighbor edge and draws its guide', () => {
    // Raw right edge at 695: within 8 px of the neighbor's left edge at 700.
    const result = snapResize({
      start,
      handle: 'e',
      dx: 195,
      dy: 0,
      keepAspect: true,
      targets: [neighbor],
      threshold: 8,
    });

    expect(result.box.width).toBe(600);
    expect(result.box.x).toBe(100);
    expect(result.guides).toHaveLength(1);
    expect(result.guides[0]).toMatchObject({ axis: 'x', position: 700 });
  });

  it('does not snap beyond the threshold', () => {
    const result = snapResize({
      start,
      handle: 'e',
      dx: 180,
      dy: 0,
      keepAspect: true,
      targets: [neighbor],
      threshold: 8,
    });

    expect(result.box.width).toBe(580);
    expect(result.guides).toHaveLength(0);
  });

  it('snaps a locked corner on one axis and lets the other follow the ratio', () => {
    // The right edge lands at 697 and snaps to 700; the height follows 16:9.
    const result = snapResize({
      start,
      handle: 'se',
      dx: 197,
      dy: 0,
      keepAspect: true,
      targets: [neighbor],
      threshold: 8,
    });

    expect(result.box.width).toBe(600);
    expect(result.box.height).toBe(Math.round(600 * 225 / 400));
  });

  it('keeps the minimum size even when a neighbor line is within the threshold', () => {
    // Dragged far past the left side the edge sits at 108; a line at 113 must not pull the box up to 13 wide.
    const near = { box: {
      x: 113,
      y: 600,
      width: 100,
      height: 100,
    }, padding: NO_PADDING } as const satisfies SnapItem;
    const result = snapResize({
      start,
      handle: 'e',
      dx: -2000,
      dy: 0,
      keepAspect: false,
      targets: [near],
      threshold: 8,
    });

    expect(result.box.width).toBe(MIN_SIZE);
    expect(result.guides).toHaveLength(0);
  });

  it('snaps a free bottom edge to the neighbor bottom edge', () => {
    const result = snapResize({
      start,
      handle: 's',
      dx: 0,
      dy: 472,
      keepAspect: false,
      targets: [neighbor],
      threshold: 8,
    });

    expect(result.box.y + result.box.height).toBe(800);
  });
});
