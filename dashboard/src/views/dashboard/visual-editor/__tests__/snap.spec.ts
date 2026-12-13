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

import { NO_PADDING, snapMove, unionBox, type SnapItem, type SnapResult } from '../components/snap';

const canvas = { box: {
  x: 0,
  y: 0,
  width: 1920,
  height: 1080,
}, padding: NO_PADDING } as const satisfies SnapItem;

// Stoney's case: Now Playing keeps 16 px padding at the bottom, the queue 16 px at the top; flush they leave 32 px.
const nowPlaying = {
  box: {
    x: 100,
    y: 100,
    width: 400,
    height: 200,
  },
  padding: {
    top: 16,
    right: 16,
    bottom: 16,
    left: 16,
  },
} as const satisfies SnapItem;
const queue = {
  box: {
    x: 100,
    y: 330,
    width: 400,
    height: 300,
  },
  padding: {
    top: 16,
    right: 16,
    bottom: 16,
    left: 16,
  },
} as const satisfies SnapItem;

describe('snapMove', () => {
  it('snaps the queue flush under Now Playing and reports the 32 px content gap', () => {
    // Dragged up 27 px: the queue top lands at 303, 3 px under the Now Playing bottom at 300.
    const result: SnapResult = snapMove(queue, 0, -27, [nowPlaying, canvas], 8);

    expect(result.dy).toBe(-30);
    expect(queue.box.y + result.dy).toBe(300);
    const horizontal = result.guides.find((guide) => guide.axis === 'y');

    expect(horizontal?.position).toBe(300);
    expect(horizontal?.gap).toBe(32);
  });

  it('lines up padded content edges, not only outer edges', () => {
    const plain = { box: {
      x: 0,
      y: 700,
      width: 100,
      height: 50,
    }, padding: NO_PADDING } as const satisfies SnapItem;
    // Moving right 114 puts its left edge at 114, 2 px short of Now Playing's content edge at 116.
    const result: SnapResult = snapMove(plain, 114, 0, [nowPlaying], 4);

    expect(result.dx).toBe(116);

    expect(result.guides[0]).toMatchObject({
      axis: 'x',
      position: 116,
      gap: null,
    });
  });

  it('snaps to the canvas center', () => {
    const item = { box: {
      x: 0,
      y: 0,
      width: 200,
      height: 100,
    }, padding: NO_PADDING } as const satisfies SnapItem;
    const result: SnapResult = snapMove(item, 857, 0, [canvas], 8);

    expect(result.dx).toBe(860);
  });

  it('leaves a move far from every line as it is', () => {
    const item = { box: {
      x: 600,
      y: 600,
      width: 37,
      height: 41,
    }, padding: NO_PADDING } as const satisfies SnapItem;
    const result: SnapResult = snapMove(item, 23, 19, [canvas], 4);

    expect(result).toEqual({
      dx: 23,
      dy: 19,
      guides: [],
    });
  });
});

describe('unionBox', () => {
  it('wraps linked widgets so they move as one unit', () => {
    expect(unionBox([nowPlaying.box, queue.box])).toEqual({
      x: 100,
      y: 100,
      width: 400,
      height: 530,
    });
  });
});
