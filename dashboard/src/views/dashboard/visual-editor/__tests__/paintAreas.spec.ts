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

import { hitsAt } from '../components/pick';
import {
  createPaintAreas,
  paintReportOf,
  pickArea,
  withPaintReporter,
  type PaintReport,
} from '../components/paintAreas';

const canvas = { width: 2560, height: 1440 } as const;
const fullScreen = {
  x: 0,
  y: 0,
  ...canvas,
} as const;

// Stoney's Logo: a 1920 x 1080 browser source scaled to the canvas that draws its logo near the top-left.
const logoPaint = {
  x: 80,
  y: 120,
  width: 320,
  height: 60,
  viewWidth: 1920,
  viewHeight: 1080,
} as const satisfies PaintReport;

describe('pickArea', () => {
  it('maps the drawn part of a full-screen widget onto the canvas', () => {
    const area = pickArea(fullScreen, logoPaint, canvas);

    expect(area.x).toBeCloseTo(106.667, 2);
    expect(area.y).toBeCloseTo(160, 2);
    expect(area.width).toBeCloseTo(426.667, 2);
    expect(area.height).toBeCloseTo(80, 2);
  });

  it('keeps the whole box when the widget draws nothing, or is not full-screen', () => {
    expect(pickArea(fullScreen, null, canvas)).toEqual(fullScreen);

    const card = {
      x: 100,
      y: 100,
      width: 400,
      height: 200,
    } as const;

    expect(pickArea(card, logoPaint, canvas)).toEqual(card);
  });

  it('lets a click on the drawn logo pick the logo over a wide bar under it', () => {
    const bar = {
      x: 0,
      y: 150,
      width: 2000,
      height: 200,
    } as const;
    const logo = pickArea(fullScreen, logoPaint, canvas);
    const hits = hitsAt([{ id: 'logo', box: logo }, { id: 'bar', box: bar }], { x: 500, y: 200 }, canvas);

    expect(hits[0]).toBe('logo');
  });
});

describe('paintReportOf', () => {
  it('reads a paint message and refuses anything else', () => {
    expect(paintReportOf({ __nnzPaint: logoPaint })).toEqual(logoPaint);
    expect(paintReportOf({ __nnzPaint: null })).toBeNull();
    expect(paintReportOf({ __nnzPaint: { x: 'a' } })).toBeUndefined();
    expect(paintReportOf({ other: 1 })).toBeUndefined();
    expect(paintReportOf('text')).toBeUndefined();
  });
});

describe('createPaintAreas', () => {
  it('keeps the latest report per widget until it is removed', () => {
    const areas = createPaintAreas();

    areas.set('logo', logoPaint);
    expect(areas.get('logo')).toEqual(logoPaint);

    areas.remove('logo');
    expect(areas.get('logo')).toBeNull();
  });
});

describe('withPaintReporter', () => {
  it('adds the reporter script to the widget document', () => {
    const page = withPaintReporter('<html><body>hi</body></html>');

    expect(page.startsWith('<html><body>hi</body></html>')).toBe(true);
    expect(page).toContain('__nnzPaint');
  });
});
