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

import { canvasOf, fixtureLayers, frameOf, mainScenes, type FixtureItem } from '../components/obsFixture';
import { loadFixture, type SetupId } from '../components/setups';
import { settingReadouts } from '../components/settingRows';
import { flatLayers, isDrawn, obsItem, widgetMatcher } from '../components/useSceneLayers';
import type { Widget, WidgetSettingsField } from '@/api/widgets';
import type { TextOf } from '@/composables/useLocalizedText';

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

describe('setup fixtures', () => {
  it.each([
    ['live', 4, 'Main'],
    ['kitte', 53, 'Starting soon'],
    ['aaoa', 16, 'Soon'],
    ['jakob', 17, '01 - Silence'],
  ] as const satisfies readonly (readonly [SetupId, number, string])[])(
    '%s loads %i main-canvas scenes and opens on %s',
    async (setup, scenes, current) => {
      const fixture = await loadFixture(setup);

      expect(mainScenes(fixture)).toHaveLength(scenes);
      expect(mainScenes(fixture).map((scene) => scene.name)).toContain(current);
      expect(fixture.currentScene).toBe(current);
    },
  );

  it('keeps vertical twins and separators off the main canvas', async () => {
    const jakob = await loadFixture('jakob');
    const aaoa = await loadFixture('aaoa');

    expect(mainScenes(jakob).some((scene) => scene.name.startsWith('V - '))).toBe(false);
    expect(mainScenes(aaoa).map((scene) => scene.name)).not.toContain('Vertical Scene');
    expect(mainScenes(aaoa).map((scene) => scene.name)).not.toContain('--- --- --- ---');
  });

  it('opens Stoney\'s Widgets group on its 14 widgets at their real canvas places', async () => {
    const stoney = await loadFixture('live');
    const layers = fixtureLayers(stoney, 'Main');
    const widgets = layers.find((layer) => layer.name === 'Widgets');
    const chat = widgets?.children.find((child) => child.name === 'Chat');

    expect(canvasOf(stoney)).toEqual({ width: 2560, height: 1440 });
    expect(widgets?.kind).toBe('group');
    expect(widgets?.children).toHaveLength(14);
    // The group's items move under the group row, so they are not also top-level rows.
    expect(layers.filter((layer) => layer.name === 'Chat')).toHaveLength(0);
    // Chat: 520x800 browser source, 97 px cut off the bottom, at (1797, 4) scaled 1.3442 x 1.345 inside the group,
    // which sits at (0, 0) scaled 1.0257: on the canvas it starts at (1843.2, 4.1).
    expect(chat?.frame?.x).toBeCloseTo(1797 * 1.0257, 1);
    expect(chat?.frame?.y).toBeCloseTo(4 * 1.0257, 1);
    expect(chat?.frame?.width).toBeCloseTo(520 * 1.3442 * 1.0257, 1);

    expect(chat?.frame?.crop).toEqual({
      left: 0,
      top: 0,
      right: 0,
      bottom: 97,
    });

    expect(widgets?.children.find((child) => child.name === 'SpotifyWidget')?.shown).toBe(false);
  });

  // The widget ids come from the widgetId in each browser source's overlay address, in the bot's id form; the names
  // are the channel's real widget names (checked against the bot's widget list on 2026-12-14).
  it('shows each of Stoney\'s widgets in the browser source whose address names its id', async () => {
    const stoney = await loadFixture('live');
    const widgets = [
      ['01KXW6EG5CFT5SG97KNNP2BK1F', 'Twitch Chat Overlay'],
      ['01M8A1HXEVFAEVMGBXYE9QB4N5', 'Chat Box'],
      ['01M5A73GNTEC6APSA1JTTV2K4N', 'Music Player'],
      ['01M4CGYW7MF1Z8VEP60CHSS4K2', 'TTS Caption'],
      ['01KXW6EVSMEB8VN25S5XSYQDMJ', 'Feather Alert'],
      ['01KXW6EQD0FAMBK820SFFPND6V', 'Logo badge'],
      ['01KXW6EP7TENJBVH7HRN05P91Y', 'Spotify NowPlaying'],
      ['01M8C870T1EZ2BE06G5K1XV2VS', 'Now Playing'],
      ['01KXW6EV18E53T0JRD94A0DKKK', 'Leaderboard'],
    ].map(([id, name]) => ({ id, name }) as object as Widget);
    const layers = fixtureLayers(stoney, 'Main', widgetMatcher(widgets));
    const groupItems = layers
      .filter((layer) => layer.name === 'Widgets' || layer.name === 'NomzBot')
      .flatMap((group) => group.children);
    const shown = Object.fromEntries(groupItems.map((child) => [child.name, child.widgetId]));

    expect(shown).toMatchObject({
      Chat: '01KXW6EG5CFT5SG97KNNP2BK1F',
      'Chat Box': '01M8A1HXEVFAEVMGBXYE9QB4N5',
      Music: '01M5A73GNTEC6APSA1JTTV2K4N',
      TTS: '01M4CGYW7MF1Z8VEP60CHSS4K2',
      FeatherEvent: '01KXW6EVSMEB8VN25S5XSYQDMJ',
      Badge: '01KXW6EQD0FAMBK820SFFPND6V',
      SpotifyWidget: '01KXW6EP7TENJBVH7HRN05P91Y',
      'Now Playing': '01M8C870T1EZ2BE06G5K1XV2VS',
      Leaderboard: '01KXW6EV18E53T0JRD94A0DKKK',
      // The control page is no widget: it stays a named box.
      'Bot Control': null,
    });
  });

  it('keeps a browser source whose widget the channel no longer has as a named box', async () => {
    const stoney = await loadFixture('live');
    const noWidgets = widgetMatcher([]);
    const layers = flatLayers(fixtureLayers(stoney, 'Main', noWidgets));
    const browser = layers.find((layer) => layer.name === 'Browser');

    expect(browser?.widgetId).toBeNull();
  });

  it('never shows a widget in a source that is not a browser source', async () => {
    const jakob = await loadFixture('jakob');
    const scene = 'Coding [t][s][i]';
    const plain = flatLayers(fixtureLayers(jakob, scene));
    const capture = plain.find((layer) => layer.kind === 'source' && layer.inputKind !== 'browser_source');
    const browser = plain.find((layer) => layer.inputKind === 'browser_source');
    const named = [capture?.name, browser?.name]
      .map((name) => ({ id: `id:${name}`, name }) as object as Widget);
    const matcher = widgetMatcher(named);
    const matched = flatLayers(fixtureLayers(jakob, scene, matcher));

    expect(matched.find((layer) => layer.name === capture?.name)?.widgetId).toBeNull();
    expect(matched.find((layer) => layer.name === browser?.name)?.widgetId).toBe(`id:${browser?.name}`);
  });

  it('lists a scene top first and places every drawn item on the canvas', async () => {
    const kitte = await loadFixture('kitte');
    const layers = fixtureLayers(kitte, 'Starting soon');
    const satisfactory = layers.find((layer) => layer.name === 'Satisfactory');

    expect(layers).toHaveLength(5);
    expect(layers[0]?.name).toBe('Satisfactory');
    expect(satisfactory?.inputKind).toBe('game_capture');
    expect(satisfactory?.shown).toBe(false);
    expect(satisfactory?.frame).toMatchObject({ x: 485, y: 53 });
    expect(satisfactory?.frame?.width).toBeCloseTo(1920 * 0.3812, 1);
  });

  // Stoney's "Music" browser source reports 1 x 1 in his collection: it drew as a dot nobody could grab.
  it.each(['live', 'kitte', 'aaoa', 'jakob'] as const satisfies readonly SetupId[])(
    '%s: every shown item OBS draws covers at least 8 x 8 canvas pixels',
    async (setup) => {
      const fixture = await loadFixture(setup);
      const small = (length: number | undefined): boolean => Math.abs(length ?? 0) < 8;
      const tiny = mainScenes(fixture)
        .flatMap((scene) => flatLayers(fixtureLayers(fixture, scene.name))
          .map((layer) => ({ scene: scene.name, layer })))
        .filter(({ layer }) => layer.shown && layer.frame !== null && isDrawn(layer.frame))
        .filter(({ layer }) => small(layer.frame?.width) || small(layer.frame?.height))
        .map(({ scene, layer }) => `${scene} / ${layer.name} ${layer.frame?.width}x${layer.frame?.height}`);

      expect(tiny).toEqual([]);
    },
  );

  it('gives a browser source with no known size the whole canvas', async () => {
    const stoney = await loadFixture('live');
    const music = flatLayers(fixtureLayers(stoney, 'Main')).find((layer) => layer.name === 'Music');

    expect(music?.frame).toMatchObject({ width: 2560, height: 1440 });
  });

  it('keeps audio sources in the layers but off the canvas', async () => {
    const jakob = await loadFixture('jakob');
    const all = flatLayers(mainScenes(jakob).flatMap((scene) => fixtureLayers(jakob, scene.name)));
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

  // kittE's "brb" game captures sit at scale 0: OBS draws nothing, so the canvas must not draw a box either.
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
