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

import { canvasOf, fixtureLayers } from '../components/obsFixture';
import { grabbed, hitsAt, nextHit, type PickBox, type Point } from '../components/pick';
import { loadFixture } from '../components/setups';
import type { Box } from '../components/snap';
import { flatLayers, isDrawn } from '../components/useSceneLayers';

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

const fullHd = { width: 1920, height: 1080 };

describe('canvas pick', () => {
  it('lists the smallest box under the pointer first, whatever the paint order', () => {
    expect(hitsAt([middle, card], { x: 200, y: 150 }, fullHd)).toEqual(['now-playing', 'chat']);
    expect(hitsAt([card, middle], { x: 200, y: 150 }, fullHd)).toEqual(['now-playing', 'chat']);
    expect(hitsAt([card], { x: 1000, y: 900 }, fullHd)).toEqual([]);
  });

  it('leaves the full-canvas box out where a smaller box is under the pointer', () => {
    expect(hitsAt([card, fullScreen, middle], { x: 200, y: 150 }, fullHd)).toEqual(['now-playing', 'chat']);
  });

  it('keeps a selected full-canvas box under the pointer, so a press there drags it', () => {
    const hits: string[] = hitsAt([card, fullScreen, middle], { x: 200, y: 150 }, fullHd, 'alerts');

    expect(hits).toEqual(['now-playing', 'chat', 'alerts']);
    expect(grabbed(hits, 'alerts')).toBe('alerts');
    expect(nextHit(hits, 'alerts')).toBe('now-playing');
  });

  it('keeps every full-canvas box in the cycle where no small box is, even with one selected', () => {
    const stage = { id: 'stage', box: fullScreen.box } as const satisfies PickBox;

    expect(hitsAt([fullScreen, stage, card], { x: 1000, y: 900 }, fullHd, 'alerts')).toEqual(['stage', 'alerts']);
  });

  it('picks the full-canvas box where no smaller box is under the pointer', () => {
    expect(hitsAt([fullScreen, card], { x: 1000, y: 900 }, fullHd)).toEqual(['alerts']);
  });

  it('puts the top box first when two boxes are the same size', () => {
    const twin = { id: 'twin', box: card.box } as const satisfies PickBox;

    expect(hitsAt([card, twin], { x: 200, y: 150 }, fullHd)).toEqual(['twin', 'now-playing']);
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

// Stoney: "I should not have to fight over which widget I want to click. If the full screen widgets have a large
// area that are not covered by small widgets, then the small widgets should have their individual cycle."
describe('canvas pick on Stoney Main', async () => {
  const stoney = await loadFixture('live');
  const canvas = canvasOf(stoney);
  // fixtureLayers lists the top layer first; the canvas paints the bottom one first.
  const boxes = flatLayers(fixtureLayers(stoney, 'Main'))
    .reverse()
    .flatMap((layer) =>
      layer.frame !== null && isDrawn(layer.frame)
        ? [{ id: layer.name, box: layer.frame }]
        : []);
  const chatBox = boxes.find((item) => item.id === 'Chat Box')?.box;
  const fullCanvas = ['Alerts', 'Stage '];
  const centerOf = (box: Box) => ({
    x: box.x + box.width / 2,
    y: box.y + box.height / 2,
  }) as const satisfies Point;

  it('selects Chat Box first on a click under the full-canvas Alerts and Stage', () => {
    expect(chatBox).toBeDefined();
    const hits = hitsAt(boxes, centerOf(chatBox!), canvas);

    expect(hits[0]).toBe('Chat Box');
    // With Alerts selected, the press must still grab Chat Box, not keep the full-canvas Alerts.
    expect(grabbed(hits, 'Alerts')).toBe('Chat Box');
  });

  it('never cycles to Alerts or Stage on repeated clicks where small widgets sit', () => {
    const hits = hitsAt(boxes, centerOf(chatBox!), canvas);
    const click = (seen: string[]): string[] => [...seen, nextHit(hits, seen.at(-1)!)];
    const visited = hits.reduce<string[]>(click, [hits[0]!]);

    expect(visited.length).toBeGreaterThan(1);
    expect(visited.filter((id) => fullCanvas.includes(id))).toEqual([]);
  });

  it('selects a full-canvas widget on a spot no smaller widget covers', () => {
    // Right of Claude and Spotify Widget, between SR Queue and Now Playing: only full-canvas boxes lie here.
    const hits = hitsAt(boxes, { x: 2550, y: 1260 }, canvas);

    expect(hits).toEqual(expect.arrayContaining(fullCanvas));
    expect(hits.length).toBeGreaterThan(0);
  });
});
