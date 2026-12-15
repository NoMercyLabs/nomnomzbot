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

// A scene in the editor must look like the same scene in OBS. Every expected box below is worked out by hand from
// the OBS numbers (position, scale, alignment, bounds, crop, rotation); none comes from the code under test.
import { describe, expect, it } from 'vitest';

import type { ObsItemTransform, ObsLayoutItem, ObsSceneLayout } from '@/api/obs';
import type { Widget } from '@/api/widgets';

import { fixtureFromLayout } from '../components/layoutFixture';
import {
  fixtureLayers,
  frameOf,
  type FixtureItem,
  type FixtureScene,
  type FixtureSource,
  type ObsFixture,
} from '../components/obsFixture';
import { contentLayout, rectInBox, type SourceFit } from '../components/sourceFit';
import {
  canvasItemOf,
  flatLayers,
  widgetMatcher,
  widgetOwners,
  type ObsLayer,
} from '../components/useSceneLayers';

const item = (patch: Partial<FixtureItem>): FixtureItem => ({
  id: 1,
  name: 'Item',
  visible: true,
  locked: false,
  x: 0,
  y: 0,
  scaleX: 1,
  scaleY: 1,
  rotation: 0,
  align: 5,
  boundsType: 0,
  boundsW: 0,
  boundsH: 0,
  crop: [0, 0, 0, 0],
  kind: 'image_source',
  ...patch,
});

const fixtureOf = (
  scenes: FixtureScene[],
  groups: FixtureScene[] = [],
  sources: FixtureSource[] = [],
): ObsFixture => ({
  label: 'Test',
  canvas: [1920, 1080],
  currentScene: scenes[0]?.name ?? '',
  sources,
  groups,
  scenes,
});

const source = (name: string, kind: string, width: number, height: number): FixtureSource => ({
  name,
  kind,
  filters: [],
  size: [width, height],
});

describe('a nested scene opens like a group', () => {
  const fixture = fixtureOf(
    [
      {
        name: 'Main',
        items: [item({
          id: 1,
          name: 'Overlays',
          kind: 'scene',
          x: 100,
          y: 50,
          scaleX: 0.5,
          scaleY: 0.5,
        })],
      },
      {
        name: 'Overlays',
        items: [item({
          id: 4,
          name: 'Cam',
          kind: 'dshow_input',
          x: 200,
          y: 100,
        })],
      },
    ],
    [],
    [source('Cam', 'dshow_input', 640, 360)],
  );

  it('lists the scene\'s own items under it, placed by the scene\'s scale', () => {
    const [overlays] = fixtureLayers(fixture, 'Main');

    expect(overlays?.kind).toBe('scene');
    expect(overlays?.children.map((child) => child.id)).toEqual(['1.4']);

    // The scene sits at (100, 50) at half size: the camera at (200, 100) in it lands at (100 + 100, 50 + 50),
    // and its 640 x 360 picture is 320 x 180.
    expect(overlays?.children[0]?.frame).toMatchObject({
      x: 200,
      y: 100,
      width: 320,
      height: 180,
    });
  });

  it('stops at a scene that contains itself', () => {
    const loop = fixtureOf([{
      name: 'Loop',
      items: [item({
        id: 1,
        name: 'Loop',
        kind: 'scene',
      })],
    }]);
    const [self] = fixtureLayers(loop, 'Loop');

    expect(self?.kind).toBe('scene');
    expect(self?.children).toEqual([]);
  });

  it('stops 16 scenes deep, so 17 rows stack at most', () => {
    const chain = Array.from({ length: 30 }, (_, index): FixtureScene => ({
      name: `S${index}`,
      items: [item({
        id: 1,
        name: `S${index + 1}`,
        kind: 'scene',
      })],
    }));
    const depthOf = (layers: readonly ObsLayer[]): number =>
      layers.length === 0
        ? 0
        : 1 + Math.max(...layers.map((layer) => depthOf(layer.children)));

    const layers = fixtureLayers(fixtureOf(chain), 'S0');

    expect(depthOf(layers)).toBe(17);
  });

  it('hides what a hidden nested scene holds', () => {
    const hidden = fixtureOf(
      [
        {
          name: 'Main',
          items: [item({
            id: 1,
            name: 'Overlays',
            kind: 'scene',
            visible: false,
          })],
        },
        { name: 'Overlays', items: [item({
          id: 4,
          name: 'Cam',
          kind: 'dshow_input',
        })] },
      ],
      [],
      [source('Cam', 'dshow_input', 640, 360)],
    );

    expect(fixtureLayers(hidden, 'Main')[0]?.children[0]?.shown).toBe(false);
  });
});

describe('a source in a group and at the top level', () => {
  const group = item({
    id: 1,
    name: 'G',
    kind: 'group',
  });

  it('keeps the top-level item that shares a name with a group item', () => {
    const fixture = fixtureOf(
      [{ name: 'Main', items: [item({
        id: 2,
        name: 'Cam',
        x: 10,
      }), group] }],
      [{ name: 'G', items: [item({
        id: 9,
        name: 'Cam',
        x: 20,
      })] }],
    );
    const layers = fixtureLayers(fixture, 'Main');

    expect(layers.map((layer) => layer.id)).toEqual(['1', '2']);
    expect(layers[0]?.children.map((child) => child.id)).toEqual(['1.9']);
  });

  it('still drops the scene\'s own entry of a group item, by its id', () => {
    const fixture = fixtureOf(
      [{ name: 'Main', items: [item({ id: 9, name: 'Cam' }), group] }],
      [{ name: 'G', items: [item({
        id: 9,
        name: 'Cam',
        x: 20,
      })] }],
    );

    expect(fixtureLayers(fixture, 'Main').map((layer) => layer.id)).toEqual(['1']);
  });
});

describe('a group\'s own look reaches its items', () => {
  const group = (patch: Partial<FixtureItem>): FixtureItem => item({
    id: 1,
    name: 'G',
    kind: 'group',
    ...patch,
  });
  const cam = item({
    id: 5,
    name: 'Cam',
    kind: 'dshow_input',
    x: 100,
    y: 50,
  });
  const sources = [source('G', 'group', 400, 200), source('Cam', 'dshow_input', 40, 20)];

  const childOf = (parent: FixtureItem) => {
    const fixture = fixtureOf([{ name: 'Main', items: [parent] }], [{ name: 'G', items: [cam] }], sources);

    return fixtureLayers(fixture, 'Main')[0]?.children[0];
  };

  it('hides every item of a hidden group', () => {
    expect(childOf(group({ visible: false }))?.shown).toBe(false);
    expect(childOf(group({ visible: true }))?.shown).toBe(true);
  });

  it('puts a centered group at half size around its position', () => {
    // The 400 x 200 group is 200 x 100 at half size, centered on (1000, 500): its corner is (900, 450). The camera
    // at (100, 50) in the group is at (900 + 50, 450 + 25).
    expect(childOf(group({
      x: 1000,
      y: 500,
      align: 0,
      scaleX: 0.5,
      scaleY: 0.5,
    }))?.frame).toMatchObject({
      x: 950,
      y: 475,
      width: 20,
      height: 10,
    });
  });

  it('turns an item with its group', () => {
    // Turned 90 degrees clockwise around (1000, 500), the offset (100, 50) of the camera becomes (-50, 100).
    const frame = childOf(group({
      x: 1000,
      y: 500,
      rotation: 90,
    }))?.frame;

    expect(frame?.x).toBeCloseTo(950, 5);
    expect(frame?.y).toBeCloseTo(600, 5);
    expect(frame?.rotation).toBe(90);
  });

  it('starts the items where the group\'s crop cuts', () => {
    // 20 pixels cut off the group's left edge move its content 20 pixels left: the camera at 100 sits at 1000 + 80.
    expect(childOf(group({
      x: 1000,
      y: 500,
      crop: [20, 0, 0, 0],
    }))?.frame).toMatchObject({ x: 1080, y: 550 });
  });
});

describe('a flipped source', () => {
  const size = { width: 200, height: 100 };

  it('keeps its absolute size and extends to the left of a top-left anchor', () => {
    const frame = frameOf(item({
      x: 500,
      y: 300,
      scaleX: -1,
    }), size);

    // Mirrored at scale -1 from the top-left anchor (500, 300), the picture covers x from 300 to 500.
    expect(frame).toMatchObject({
      x: 300,
      y: 300,
      width: 200,
      height: 100,
    });

    expect(frame.fit.mirrorX).toBe(true);
    expect(frame.fit.mirrorY).toBe(false);
  });

  it('stays in place around a centered anchor', () => {
    expect(frameOf(item({
      x: 500,
      y: 300,
      align: 0,
      scaleY: -2,
    }), size)).toMatchObject({
      x: 400,
      y: 200,
      width: 200,
      height: 200,
    });
  });
});

describe('the bounds types', () => {
  const sourceFit = (patch: Partial<SourceFit>): SourceFit => ({
    size: { width: 1920, height: 1080 },
    crop: {
      left: 0,
      top: 0,
      right: 0,
      bottom: 0,
    },
    bounds: 'stretch',
    align: 0,
    mirrorX: false,
    mirrorY: false,
    ...patch,
  });

  it('reads the bounds type and its alignment from the item', () => {
    const frame = frameOf(item({
      boundsType: 3,
      boundsW: 800,
      boundsH: 800,
      boundsAlign: 4,
    }), { width: 1920, height: 1080 });

    expect(frame.fit).toMatchObject({ bounds: 'outer', align: 4 });
    expect(frame).toMatchObject({ width: 800, height: 800 });
  });

  it('stretches to the whole box', () => {
    const layout = contentLayout({ width: 800, height: 800 }, sourceFit({ bounds: 'stretch' }));

    expect(layout?.scaleX).toBeCloseTo(800 / 1920, 9);
    expect(layout?.scaleY).toBeCloseTo(800 / 1080, 9);
    expect(layout).toMatchObject({ x: 0, y: 0 });
  });

  it.each([
    ['center', 0, 175],
    ['top', 4, 0],
    ['bottom', 8, 350],
  ] as const satisfies readonly (readonly [string, number, number])[])(
    'fits inside the box and sits at the %s',
    (_name, align, y) => {
      // 800 / 1920 = 0.41667 wins over 800 / 1080: the picture is 800 x 450 in an 800 x 800 box.
      const layout = contentLayout({ width: 800, height: 800 }, sourceFit({ bounds: 'inner', align }));

      expect(layout?.scaleX).toBeCloseTo(800 / 1920, 9);
      expect(layout?.scaleY).toBeCloseTo(800 / 1920, 9);
      expect(layout?.x).toBeCloseTo(0, 9);
      expect(layout?.y).toBeCloseTo(y, 9);
    },
  );

  it('covers the box and spills over it evenly', () => {
    // 800 / 1080 = 0.74074 wins: the picture is 1422.2 x 800, so 311.1 hangs over each side.
    const layout = contentLayout({ width: 800, height: 800 }, sourceFit({ bounds: 'outer' }));

    expect(layout?.scaleX).toBeCloseTo(800 / 1080, 9);
    expect(layout?.x).toBeCloseTo((800 - 1920 * (800 / 1080)) / 2, 9);
    expect(layout?.y).toBeCloseTo(0, 9);
  });

  it('scales to the width and to the height of the box', () => {
    // A 1000 x 300 box: the width gives 1000 / 1920 = 0.52083 (picture 1000 x 562.5), the height 300 / 1080 = 0.27778.
    const wide = contentLayout({ width: 1000, height: 300 }, sourceFit({ bounds: 'width' }));
    const high = contentLayout({ width: 1000, height: 300 }, sourceFit({ bounds: 'height' }));

    expect(wide?.scaleX).toBeCloseTo(1000 / 1920, 9);
    expect(wide?.y).toBeCloseTo((300 - 562.5) / 2, 9);
    expect(high?.scaleX).toBeCloseTo(300 / 1080, 9);
    expect(high?.x).toBeCloseTo((1000 - 1920 * (300 / 1080)) / 2, 9);
  });

  it('scales down only what is too big', () => {
    const big = contentLayout({ width: 960, height: 540 }, sourceFit({ bounds: 'max' }));
    const small = contentLayout({ width: 3840, height: 2160 }, sourceFit({ bounds: 'max' }));

    expect(big?.scaleX).toBeCloseTo(0.5, 9);
    expect(small?.scaleX).toBeCloseTo(1, 9);
    expect(small?.x).toBeCloseTo(960, 9);
    expect(small?.y).toBeCloseTo(540, 9);
  });
});

describe('crop cuts the picture and never squeezes it', () => {
  const crop = {
    left: 100,
    top: 0,
    right: 0,
    bottom: 0,
  };
  const fit = {
    size: { width: 800, height: 600 },
    crop,
    bounds: 'stretch',
    align: 0,
    mirrorX: false,
    mirrorY: false,
  } as const satisfies SourceFit;

  it('keeps the scale of the whole source and moves it left by the cut', () => {
    // 100 of 800 pixels cut at half scale: the visible 700 x 600 is 350 x 300, and the source starts 50 left of it.
    expect(contentLayout({ width: 350, height: 300 }, fit)).toMatchObject({
      x: -50,
      y: 0,
      scaleX: 0.5,
      scaleY: 0.5,
      width: 800,
      height: 600,
      clip: crop,
    });
  });

  it('flips the whole source, cut included', () => {
    // Mirrored, source pixel 100 (the cut edge) lands on the right edge, 350, and pixel 800 on the left edge, 0.
    expect(contentLayout({ width: 350, height: 300 }, { ...fit, mirrorX: true })).toMatchObject({
      x: 400,
      scaleX: -0.5,
    });
  });
});

describe('a widget page runs at its source size', () => {
  it('keeps the 1920 x 1080 page of a half-scale source and scales it into the 960 x 540 box', () => {
    const frame = frameOf(item({
      scaleX: 0.5,
      scaleY: 0.5,
    }), { width: 1920, height: 1080 });

    expect(frame).toMatchObject({ width: 960, height: 540 });
    expect(frame.fit.size).toEqual({ width: 1920, height: 1080 });

    expect(contentLayout(frame, frame.fit)).toMatchObject({
      x: 0,
      y: 0,
      scaleX: 0.5,
      scaleY: 0.5,
      width: 1920,
      height: 1080,
    });
  });
});

describe('where a widget page paints, seen in its box', () => {
  const fit = {
    size: { width: 1920, height: 1080 },
    crop: {
      left: 0,
      top: 0,
      right: 0,
      bottom: 0,
    },
    bounds: 'stretch',
    align: 0,
    mirrorX: false,
    mirrorY: false,
  } as const satisfies SourceFit;
  const paint = {
    x: 100,
    y: 200,
    width: 400,
    height: 300,
  };

  it('scales a rect of the 1920 x 1080 page into the 960 x 540 box', () => {
    const layout = contentLayout({ width: 960, height: 540 }, fit);

    expect(layout && rectInBox(paint, layout)).toEqual({
      x: 50,
      y: 100,
      width: 200,
      height: 150,
    });
  });

  it('mirrors the rect with the page', () => {
    // Mirrored, page pixel 0 is the box's right edge, 960: the rect 100..500 spans 960 - 250 .. 960 - 50.
    const layout = contentLayout({ width: 960, height: 540 }, { ...fit, mirrorX: true });

    expect(layout && rectInBox(paint, layout)).toEqual({
      x: 710,
      y: 100,
      width: 200,
      height: 150,
    });
  });
});

describe('a widget id the channel does not have', () => {
  const widgets = [{ id: 'W1', name: 'Chat Box' }] as object as Widget[];
  const match = widgetMatcher(widgets);

  it('falls back to the widget the source is named after', () => {
    expect(match('chat box', 'GONE')).toBe('W1');
  });

  it('gives nothing when the name matches no widget either', () => {
    expect(match('Other', 'GONE')).toBeNull();
  });

  it('keeps the widget the address names when the channel has it', () => {
    expect(match('Other', 'W1')).toBe('W1');
  });
});

describe('a widget in two sources of one scene', () => {
  const widget = {
    id: 'W1',
    name: 'Chat Box',
    isEnabled: true,
  } as object as Widget;
  const layerOf = (id: string, x: number): ObsLayer => ({
    id,
    name: `Chat ${id}`,
    kind: 'source',
    inputKind: 'browser_source',
    shown: true,
    locked: false,
    widgetId: 'W1',
    frame: {
      ...frameOf(item({ x, name: `Chat ${id}` }), { width: 500, height: 300 }),
    },
    filters: null,
    children: [],
  });

  it('draws one item for each source, the first under the widget\'s own id', () => {
    const layers = [layerOf('3', 100), layerOf('8', 900)];
    const owners = widgetOwners(layers);
    const context = {
      widgets: new Map<string, Widget>([['W1', widget]]),
      owners,
      canvas: { width: 1920, height: 1080 },
    };
    const items = layers.flatMap((layer, index) => canvasItemOf(layer, index, context) ?? []);

    expect(items.map((drawn) => drawn.id)).toEqual(['W1', 'W1@8']);
    expect(items.map((drawn) => drawn.look.type)).toEqual(['widget', 'widget']);
    expect(items.map((drawn) => drawn.start.x)).toEqual([100, 900]);
    expect(items[1]?.selection).toEqual({ type: 'obs', id: '8' });
    expect(flatLayers(layers)).toHaveLength(2);
  });
});

describe('the filters of a live item', () => {
  const transform = {
    positionX: 0,
    positionY: 0,
    scaleX: 1,
    scaleY: 1,
    rotation: 0,
    alignment: 5,
    boundsType: 'OBS_BOUNDS_SCALE_INNER',
    boundsAlignment: 8,
    boundsWidth: 640,
    boundsHeight: 360,
    cropLeft: 0,
    cropTop: 0,
    cropRight: 0,
    cropBottom: 0,
    sourceWidth: 1280,
    sourceHeight: 720,
    width: 640,
    height: 360,
  } as const satisfies ObsItemTransform;
  const live = (filters: ObsLayoutItem['filters']): ObsSceneLayout => ({
    canvas: { width: 1920, height: 1080 },
    currentProgramScene: 'Main',
    scenes: [{
      name: 'Main',
      items: [{
        sceneItemId: 1,
        sourceName: 'Webcam',
        inputKind: 'dshow_input',
        isGroup: false,
        enabled: true,
        locked: false,
        blendMode: 'OBS_BLEND_NORMAL',
        transform,
        children: null,
        filters,
      }],
    }],
  });
  const saved: ObsFixture = {
    ...fixtureOf([], [], [{
      name: 'Webcam',
      kind: 'dshow_input',
      filters: ['saved_filter'],
      size: [1280, 720],
    }]),
  };
  const layerOf = (layout: ObsSceneLayout) =>
    fixtureLayers(fixtureFromLayout(layout, saved), 'Main')[0];

  it('uses the kinds the server sends over the saved ones', () => {
    const layer = layerOf(live([
      {
        name: 'Key',
        kind: 'chroma_key_filter_v2',
        enabled: true,
        index: 0,
      },
      {
        name: 'Crop',
        kind: 'crop_filter',
        enabled: false,
        index: 1,
      },
    ]));

    expect(layer?.filters).toEqual(['chroma_key_filter_v2', 'crop_filter']);
  });

  it('takes an empty server list as no filters', () => {
    expect(layerOf(live([]))?.filters).toEqual([]);
  });

  it('keeps the saved filters when the server sends no list', () => {
    expect(layerOf(live(undefined))?.filters).toEqual(['saved_filter']);
  });

  it('reads the bounds alignment the server sends', () => {
    expect(layerOf(live([]))?.frame?.fit).toMatchObject({ bounds: 'inner', align: 8 });
  });
});
