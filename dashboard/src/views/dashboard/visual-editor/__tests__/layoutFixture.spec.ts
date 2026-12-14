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

import type { ObsItemTransform, ObsLayoutItem, ObsSceneLayout } from '@/api/obs';

import { fixtureFromLayout } from '../components/layoutFixture';
import { fixtureLayers, mainScenes, type ObsFixture } from '../components/obsFixture';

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

const item = (patch: Partial<ObsLayoutItem>): ObsLayoutItem => ({
  sceneItemId: 1,
  sourceName: 'Item',
  inputKind: 'image_source',
  isGroup: false,
  enabled: true,
  locked: false,
  blendMode: 'OBS_BLEND_NORMAL',
  transform: transform({}),
  children: null,
  ...patch,
});

// The live answer for one scene, bottom first as OBS sends it: a nested scene, a group, and the Pop browser source.
const layout: ObsSceneLayout = {
  canvas: { width: 1920, height: 1080 },
  currentProgramScene: 'Main',
  scenes: [
    {
      name: 'Main',
      items: [
        item({
          sceneItemId: 3,
          sourceName: 'Background',
          inputKind: null,
        }),
        item({
          sceneItemId: 7,
          sourceName: 'Cams',
          inputKind: null,
          isGroup: true,
          transform: transform({
            positionX: 100,
            positionY: 50,
            scaleX: 0.5,
            scaleY: 0.5,
          }),
          children: [
            item({
              sceneItemId: 1,
              sourceName: 'Webcam',
              inputKind: 'dshow_input',
              transform: transform({
                positionX: 20,
                positionY: 40,
                sourceWidth: 1280,
                sourceHeight: 720,
              }),
            }),
          ],
        }),
        item({
          sceneItemId: 12,
          sourceName: 'Pop',
          inputKind: 'browser_source',
          locked: true,
          transform: transform({
            positionX: '1500',
            positionY: 200,
            alignment: 5,
            scaleX: 0.5,
            scaleY: 0.5,
            sourceWidth: 800,
            sourceHeight: 600,
            cropLeft: 100,
          }),
        }),
      ],
    },
    { name: 'Background', items: [] },
    { name: 'V - Main', items: [] },
  ],
};

// The saved collection still carries what OBS does not answer live: filters and the widget id per browser source.
const saved: ObsFixture = {
  label: 'Saved',
  canvas: [1920, 1080],
  currentScene: 'Ending',
  widgetIds: { Pop: 'WIDGET-POP' },
  sources: [{
    name: 'Webcam',
    kind: 'dshow_input',
    filters: ['Chroma Key'],
    size: [1280, 720],
  }],
  groups: [],
  scenes: [],
};

describe('the live scene layout as a scene collection', () => {
  const live = fixtureFromLayout(layout, saved);

  it('takes the canvas, the scene on air and every main-canvas scene from OBS', () => {
    expect(live.canvas).toEqual([1920, 1080]);
    expect(live.currentScene).toBe('Main');
    expect(mainScenes(live).map((scene) => scene.name)).toEqual(['Main', 'Background']);
  });

  it('draws a live-only source, top first, at its live transform', () => {
    const layers = fixtureLayers(live, 'Main', (name, addressId) =>
      name === 'Pop'
        ? addressId ?? null
        : null);

    expect(layers.map((layer) => layer.name)).toEqual(['Pop', 'Cams', 'Background']);

    expect(layers[0]).toMatchObject({
      id: '12',
      kind: 'source',
      inputKind: 'browser_source',
      locked: true,
      widgetId: 'WIDGET-POP',
      frame: {
        x: 1500,
        y: 200,
        width: 350,
        height: 300,
      },
    });

    expect(layers[2]).toMatchObject({ kind: 'scene', frame: { width: 1920, height: 1080 } });
  });

  it('places a group child by the group transform and keeps its saved filters', () => {
    const cams = fixtureLayers(live, 'Main')[1];

    expect(cams).toMatchObject({
      id: '7',
      kind: 'group',
      frame: null,
    });

    expect(cams?.children).toHaveLength(1);

    expect(cams?.children[0]).toMatchObject({
      id: '7.1',
      name: 'Webcam',
      filters: ['Chroma Key'],
      frame: {
        x: 110,
        y: 70,
        width: 640,
        height: 360,
      },
    });
  });

  it('takes the widget behind each browser source from OBS over the saved collection', () => {
    const named: ObsSceneLayout = {
      ...layout,
      scenes: [
        {
          name: 'Main',
          items: [
            item({
              sceneItemId: 1,
              sourceName: 'Pop',
              inputKind: 'browser_source',
              widgetId: 'LIVE-POP',
            }),
            item({
              sceneItemId: 2,
              sourceName: 'Browser',
              inputKind: 'browser_source',
              widgetId: null,
            }),
          ],
        },
      ],
    };
    const stale: ObsFixture = { ...saved, widgetIds: {
      Pop: 'OLD-POP',
      Browser: 'GONE',
      Kept: 'KEPT',
    } };

    expect(fixtureFromLayout(named, stale).widgetIds).toEqual({ Pop: 'LIVE-POP', Kept: 'KEPT' });
  });

  it('works without a saved collection', () => {
    const bare = fixtureFromLayout(layout, null);

    expect(bare.widgetIds).toEqual({});
    expect(fixtureLayers(bare, 'Main')[1]?.children[0]?.filters).toEqual([]);
  });
});
