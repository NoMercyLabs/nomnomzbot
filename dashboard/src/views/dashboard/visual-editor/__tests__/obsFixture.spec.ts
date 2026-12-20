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

import { canvasOf, fixtureLayers, frameOf, hiddenSceneCount, mainScenes, type FixtureItem, type ObsFixture } from '../components/obsFixture';
import { settingReadouts } from '../components/settingRows';
import { flatLayers, isDrawn, obsItem, widgetMatcher } from '../components/useSceneLayers';
import type { Widget, WidgetSettingsField } from '@/api/widgets';
import type { TextOf } from '@/composables/useLocalizedText';

import sample from './fixtures/sample-stream.json';

const stream = sample satisfies ObsFixture;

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
  ...patch,
});

describe('made-up setup fixture', () => {
  it('keeps vertical twins and separators off the main canvas', () => {
    const names = mainScenes(stream).map((scene) => scene.name);

    expect(names).toEqual(['Main', 'Starting soon']);
    expect(stream.currentScene).toBe('Main');
  });

  it('counts the scenes it keeps off the main canvas, so the page can say so', () => {
    const hidden = stream.scenes.length - mainScenes(stream).length;

    expect(hiddenSceneCount(stream)).toBe(hidden);
    expect(hidden).toBeGreaterThan(0);
  });

  it('opens the Widgets group on its widgets at their canvas places', () => {
    const layers = fixtureLayers(stream, 'Main');
    const widgets = layers.find((layer) => layer.name === 'Widgets');
    const chat = widgets?.children.find((child) => child.name === 'Chat');

    expect(canvasOf(stream)).toEqual({ width: 2560, height: 1440 });
    expect(widgets?.kind).toBe('group');
    expect(widgets?.children).toHaveLength(3);
    // The group's items move under the group row, so they are not also top-level rows.
    expect(layers.filter((layer) => layer.name === 'Chat')).toHaveLength(0);
    // Chat: 520x800 browser source at (1797, 4) scaled 1.3442 inside the group, which is scaled 1.0257.
    expect(chat?.frame?.x).toBeCloseTo(1797 * 1.0257, 1);
    expect(chat?.frame?.y).toBeCloseTo(4 * 1.0257, 1);
    expect(chat?.frame?.width).toBeCloseTo(520 * 1.3442 * 1.0257, 1);

    expect(chat?.frame?.crop).toEqual({
      left: 0,
      top: 0,
      right: 0,
      bottom: 97,
    });

    expect(widgets?.children.find((child) => child.name === 'Hidden Pop')?.shown).toBe(false);
  });

  it('shows each widget in the browser source whose address names its id', () => {
    const widgets = [
      ['sample-chat-widget', 'Sample Chat'],
      ['sample-chat-box-widget', 'Sample Chat Box'],
      ['sample-badge-widget', 'Sample Badge'],
    ].map(([id, name]) => ({ id, name }) as object as Widget);
    const layers = fixtureLayers(stream, 'Main', widgetMatcher(widgets));
    const groupItems = layers
      .filter((layer) => layer.name === 'Widgets')
      .flatMap((group) => group.children);
    const shown = Object.fromEntries(groupItems.map((child) => [child.name, child.widgetId]));

    expect(shown).toMatchObject({
      Chat: 'sample-chat-widget',
      Badge: 'sample-badge-widget',
    });

    expect(flatLayers(layers).find((layer) => layer.name === 'Control Page')?.widgetId).toBeNull();
  });

  it('keeps a browser source whose widget the channel no longer has as a named box', () => {
    const matcher = widgetMatcher([]);
    const layers = flatLayers(fixtureLayers(stream, 'Main', matcher));
    const chat = layers.find((layer) => layer.name === 'Chat Box');

    expect(chat?.widgetId).toBeNull();
  });

  it('never shows a widget in a source that is not a browser source', () => {
    const named = ['Camera', 'Chat Box'].map((name) => ({ id: `id:${name}`, name }) as object as Widget);
    const matcher = widgetMatcher(named);
    const matched = flatLayers(fixtureLayers(stream, 'Main', matcher));

    expect(matched.find((layer) => layer.name === 'Camera')?.widgetId).toBeNull();
    expect(matched.find((layer) => layer.name === 'Chat Box')?.widgetId).toBe('id:Chat Box');
  });

  it('lists a scene top first and places every drawn item on the canvas', () => {
    const layers = fixtureLayers(stream, 'Starting soon');
    const camera = layers.find((layer) => layer.name === 'Camera');

    expect(layers).toHaveLength(1);
    expect(camera?.inputKind).toBe('video_capture_device');
    expect(camera?.shown).toBe(false);
    expect(camera?.frame).toMatchObject({ x: 485, y: 53 });
    expect(camera?.frame?.width).toBeCloseTo(1920 * 0.3812, 1);
  });

  // A browser source that reports 1 x 1 drew as a dot nobody could grab.
  it('every shown item OBS draws covers at least 8 x 8 canvas pixels', () => {
    const small = (length: number | undefined): boolean => Math.abs(length ?? 0) < 8;
    const tiny = mainScenes(stream)
      .flatMap((scene) => flatLayers(fixtureLayers(stream, scene.name))
        .map((layer) => ({ scene: scene.name, layer })))
      .filter(({ layer }) => layer.shown && layer.frame !== null && isDrawn(layer.frame))
      .filter(({ layer }) => small(layer.frame?.width) || small(layer.frame?.height))
      .map(({ scene, layer }) => `${scene} / ${layer.name} ${layer.frame?.width}x${layer.frame?.height}`);

    expect(tiny).toEqual([]);
  });

  it('gives a browser source with no known size the whole canvas', () => {
    const music = flatLayers(fixtureLayers(stream, 'Main')).find((layer) => layer.name === 'Music');

    expect(music?.frame).toMatchObject({ width: 2560, height: 1440 });
  });

  it('keeps audio sources in the layers but off the canvas', () => {
    const perScene = mainScenes(stream).flatMap((scene) => fixtureLayers(stream, scene.name));
    const all = flatLayers(perScene);
    const audio = all.filter((layer) => layer.inputKind === 'wasapi_input_capture');

    expect(audio.length).toBeGreaterThan(0);
    expect(audio.every((layer) => layer.frame === null && obsItem(layer, 0) === null)).toBe(true);
  });
});

describe('frameOf', () => {
  const size = { width: 200, height: 100 };

  it('places a centered item around its position', () => {
    expect(frameOf(item({
      x: 500,
      y: 300,
      align: 0,
    }), size)).toMatchObject({
      x: 400,
      y: 250,
      width: 200,
      height: 100,
    });
  });

  it('places a bottom-right item to the left of and above its position', () => {
    expect(frameOf(item({
      x: 500,
      y: 300,
      align: 10,
      scaleX: 2,
      scaleY: 2,
    }), size)).toMatchObject({ x: 100, y: 100 });
  });

  // A game capture at scale 0: OBS draws nothing, so the canvas must not draw a box either.
  it('keeps an item scaled to nothing at zero size, so the canvas does not draw it', () => {
    const frame = frameOf(item({ scaleX: 0, scaleY: 0 }), size);

    expect(frame).toMatchObject({ width: 0, height: 0 });
    expect(isDrawn(frame)).toBe(false);
  });

  it('uses the bounds box when the item has bounds', () => {
    expect(frameOf(item({
      boundsType: 2,
      boundsW: 640,
      boundsH: 360,
      scaleX: 3,
    }), size)).toMatchObject({ width: 640, height: 360 });
  });

  it('turns a top-right item around its anchor', () => {
    const frame = frameOf(item({
      x: 500,
      y: 0,
      align: 6,
      rotation: 90,
    }), size);

    // Turned 90 degrees, the top-left corner sits right below the anchor.
    expect(frame.x).toBeCloseTo(500, 5);
    expect(frame.y).toBeCloseTo(-200, 5);
  });
});

describe('settingReadouts', () => {
  const text: TextOf = (words, fallback) => words?.text ?? fallback;

  it('opens objects and lists of objects into labeled readouts, each value in its own look', () => {
    expect(settingReadouts({
      title: 'Hi',
      colors: { accent: '#fff', text: null },
      tags: ['a', 'b'],
      rules: [{ word: 'spam' }],
      showIndicator: false,
    }, [], text)).toEqual([
      {
        key: 'title',
        label: 'Title',
        look: 'text',
        text: 'Hi',
      },
      {
        key: 'colors.accent',
        label: 'Colors › Accent',
        look: 'color',
        color: '#fff',
      },
      {
        key: 'colors.text',
        label: 'Colors › Text',
        look: 'text',
        text: '-',
      },
      {
        key: 'tags',
        label: 'Tags',
        look: 'chips',
        items: ['a', 'b'],
      },
      {
        key: 'rules.1.word',
        label: 'Rules › 1 › Word',
        look: 'text',
        text: 'spam',
      },
      {
        key: 'showIndicator',
        label: 'Show indicator',
        look: 'switch',
        on: false,
      },
    ]);
  });

  it('uses the schema label and option words where the widget declares them', () => {
    const fields = [{
      key: 'anchor',
      label: { key: 'k.corner', text: 'Corner' },
      type: 'select',
      group: { key: 'k.look', text: 'Look' },
      default: 'top-left',
      options: [{ value: 'bottom-left', label: { key: 'k.bottomLeft', text: 'Bottom left' } }],
    }] as const satisfies WidgetSettingsField[];

    expect(settingReadouts({ anchor: 'bottom-left' }, fields, text)).toEqual([
      {
        key: 'anchor',
        label: 'Corner',
        look: 'text',
        text: 'Bottom left',
      },
    ]);
  });
});
