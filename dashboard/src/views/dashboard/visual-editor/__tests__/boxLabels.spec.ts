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

import { labelRect, shownLabels, type LabelBox } from '../components/boxLabels';

const full = {
  x: 0,
  y: 0,
  width: 1920,
  height: 1080,
};

function named(id: string, box = full): LabelBox {
  return {
    id,
    box,
    rotation: 0,
    lines: [{ text: id, size: 30 }, { text: 'OBS browser source', size: 24 }],
  };
}

describe('box labels', () => {
  // Stoney's Ending scene: Badge and Backdrop share one box; their labels drew on one spot.
  it('shows one label for boxes stacked on one spot: the top one', () => {
    expect([...shownLabels([named('Backdrop'), named('Badge')], [])]).toEqual(['Badge']);
  });

  it('shows the selected or hovered box label first, so a stacked box below still names itself', () => {
    expect([...shownLabels([named('Backdrop'), named('Badge')], ['Backdrop'])]).toEqual(['Backdrop']);
  });

  it('keeps every label of boxes that sit apart', () => {
    const left = named('Chat', {
      x: 0,
      y: 0,
      width: 600,
      height: 400,
    });
    const right = named('Alerts', {
      x: 1200,
      y: 0,
      width: 600,
      height: 400,
    });

    expect(shownLabels([left, right], [])).toEqual(new Set(['Chat', 'Alerts']));
  });

  it('never leaves two shown labels overlapping, whatever the boxes', () => {
    const boxes = Array.from({ length: 12 }, (_, index) =>
      named(`Source ${index}`, {
        x: index * 40,
        y: index * 25,
        width: 900 - index * 30,
        height: 500,
      }));
    const shown = boxes.filter((label) => shownLabels(boxes, []).has(label.id)).map(labelRect);

    for (const [index, a] of shown.entries()) {
      for (const b of shown.slice(index + 1)) {
        const width = Math.min(a.x + a.width, b.x + b.width) - Math.max(a.x, b.x);
        const height = Math.min(a.y + a.height, b.y + b.height) - Math.max(a.y, b.y);

        expect(width <= 0 || height <= 0).toBe(true);
      }
    }

    expect(shown.length).toBeGreaterThan(1);
  });

  // aaoa's rotated sources (Followers 11.6 degrees, Badge 77.64 degrees) drew labels on top of each other.
  it('measures a turned box label where the turned box draws it', () => {
    const upright = named('Badge', {
      x: 0,
      y: 0,
      width: 400,
      height: 100,
    });
    const turned = labelRect({ ...upright, rotation: 90 });

    // Turned 90 degrees around its top-left corner, the box hangs below and to the left of that corner.
    expect(turned.x + turned.width / 2).toBeCloseTo(-50, 5);
    expect(turned.y + turned.height / 2).toBeCloseTo(200, 5);
    expect(turned.height).toBeGreaterThan(turned.width);
  });
});
