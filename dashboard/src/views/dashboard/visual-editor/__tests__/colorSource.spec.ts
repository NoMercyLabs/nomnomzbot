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

import { mount } from '@vue/test-utils';
import { describe, expect, it } from 'vitest';

import type { ObsItemTransform, ObsLayoutItem, ObsSceneLayout } from '@/api/obs';

import CanvasLookView from '../components/CanvasLookView.vue';
import { fixtureFromLayout } from '../components/layoutFixture';
import { fixtureLayers } from '../components/obsFixture';
import { obsItem } from '../components/useSceneLayers';

const transform = (patch: Partial<ObsItemTransform>): ObsItemTransform => ({
  positionX: 0,
  positionY: 0,
  scaleX: 1,
  scaleY: 1,
  rotation: 0,
  alignment: 5,
  boundsType: 'OBS_BOUNDS_NONE',
  boundsAlignment: 0,
  boundsWidth: 0,
  boundsHeight: 0,
  cropLeft: 0,
  cropTop: 0,
  cropRight: 0,
  cropBottom: 0,
  sourceWidth: 0,
  sourceHeight: 0,
  width: 0,
  height: 0,
  ...patch,
});

const colorItem = (patch: Partial<ObsLayoutItem>): ObsLayoutItem => ({
  sceneItemId: 1,
  sourceName: 'Banner',
  inputKind: 'color_source_v3',
  isGroup: false,
  enabled: true,
  locked: false,
  blendMode: 'OBS_BLEND_NORMAL',
  transform: transform({
    positionX: 100,
    positionY: 50,
    sourceWidth: 640,
    sourceHeight: 120,
    width: 640,
    height: 120,
  }),
  children: null,
  ...patch,
});

const layoutOf = (items: ObsLayoutItem[]): ObsSceneLayout => ({
  canvas: { width: 1920, height: 1080 },
  currentProgramScene: 'Main',
  scenes: [{ name: 'Main', items }],
});

const drawnItem = (layoutItem: ObsLayoutItem) => {
  const fixture = fixtureFromLayout(layoutOf([layoutItem]), null);
  const [layer] = fixtureLayers(fixture, 'Main');

  return layer
    ? obsItem(layer, 0)
    : null;
};

describe('a color source in the live layout', () => {
  it('draws as a color look at its source size and place', () => {
    const drawn = drawnItem(colorItem({ color: '#c04080' }));

    expect(drawn?.look).toEqual({ type: 'color', color: '#c04080' });

    expect(drawn?.start).toMatchObject({
      x: 100,
      y: 50,
      width: 640,
      height: 120,
    });

    expect(drawn?.start.fit?.size).toEqual({ width: 640, height: 120 });
  });

  it('does the same for the older color_source kind, with its transparency', () => {
    const drawn = drawnItem(colorItem({ inputKind: 'color_source', color: '#ff000080' }));

    expect(drawn?.look).toEqual({ type: 'color', color: '#ff000080' });
  });

  it('stays a named box when OBS gave no color', () => {
    const drawn = drawnItem(colorItem({ color: null }));

    expect(drawn?.look).toEqual({ type: 'poster', kind: 'other' });
  });

  it('paints the box of the look in that color', () => {
    const drawn = drawnItem(colorItem({ color: '#c04080' }));

    if (!drawn)
      throw new Error('the color source drew nothing');

    const view = mount(CanvasLookView, {
      props: {
        item: drawn,
        placement: { ...drawn.start, ...drawn.start.fit?.size },
        labeled: true,
      },
    });
    const box = view.get('[data-ve-color]');

    expect(box.attributes('style')).toContain('background-color: rgb(192, 64, 128)');
    expect(view.find('[data-ve-poster]').exists()).toBe(false);
  });
});
