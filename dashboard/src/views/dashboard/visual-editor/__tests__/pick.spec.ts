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

import { grabbed, hitsAt, nextHit, type PickBox } from '../components/pick';

// Painted bottom first: a full-screen alert box, then a small now-playing card on top of it.
const fullScreen = { id: 'alerts', box: {
  x: 0,
  y: 0,
  width: 1920,
  height: 1080,
} } as const satisfies PickBox;
const card = { id: 'now-playing', box: {
  x: 100,
  y: 100,
  width: 400,
  height: 120,
} } as const satisfies PickBox;
const middle = { id: 'chat', box: {
  x: 50,
  y: 50,
  width: 800,
  height: 600,
} } as const satisfies PickBox;

describe('canvas pick', () => {
  it('lists the smallest box under the pointer first, whatever the paint order', () => {
    expect(hitsAt([card, fullScreen, middle], { x: 200, y: 150 })).toEqual(['now-playing', 'chat', 'alerts']);
    expect(hitsAt([fullScreen, card], { x: 1000, y: 900 })).toEqual(['alerts']);
    expect(hitsAt([card], { x: 1000, y: 900 })).toEqual([]);
  });

  it('puts the top box first when two boxes are the same size', () => {
    const twin = { id: 'twin', box: card.box } as const satisfies PickBox;

    expect(hitsAt([card, twin], { x: 200, y: 150 })).toEqual(['twin', 'now-playing']);
  });

  it('grabs the small widget on a fresh press and keeps a selected big one for dragging', () => {
    const hits: string[] = ['now-playing', 'alerts'];

    expect(grabbed(hits, null)).toBe('now-playing');
    expect(grabbed(hits, 'chat')).toBe('now-playing');
    expect(grabbed(hits, 'alerts')).toBe('alerts');
    expect(grabbed([], 'alerts')).toBeNull();
  });

  it('steps to the next bigger box on a repeated click and wraps to the smallest', () => {
    const hits: string[] = ['now-playing', 'chat', 'alerts'];

    expect(nextHit(hits, 'now-playing')).toBe('chat');
    expect(nextHit(hits, 'chat')).toBe('alerts');
    expect(nextHit(hits, 'alerts')).toBe('now-playing');
  });
});
