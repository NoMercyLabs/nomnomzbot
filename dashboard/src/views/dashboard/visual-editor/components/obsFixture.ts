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

// A streamer's OBS setup as read from their scene collection: scenes, groups and every item's transform.
import {
  AUDIO_KINDS,
  isBrowserSource,
  type CanvasSize,
  type ObsFrame,
  type ObsLayer,
  type ObsLayerKind,
  type WidgetMatch,
} from './useSceneLayers';
import { MIN_SIZE } from '@/lib/canvas/resize';

export type FixtureItem = {
  id: number;
  name: string;
  visible: boolean;
  locked: boolean;
  x: number;
  y: number;
  scaleX: number;
  scaleY: number;
  rotation: number;
  // OBS alignment bits: 1 left, 2 right, 4 top, 8 bottom; no bit on an axis is the center.
  align: number;
  boundsType: number;
  boundsW: number;
  boundsH: number;
  // Left, top, right, bottom, in source pixels.
  crop: number[];
  kind?: string;
};

export type FixtureScene = {
  name: string;
  items: FixtureItem[];
};

export type FixtureSource = {
  name: string;
  kind: string;
  filters: string[];
  size: number[] | null;
};

export type ObsFixture = {
  label: string;
  canvas: number[];
  currentScene: string;
  // The widget id in each bot browser source's overlay address, by source name, in the bot's id form.
  widgetIds?: Record<string, string>;
  sources: FixtureSource[];
  groups: FixtureScene[];
  scenes: FixtureScene[];
};

type Size = CanvasSize;

// Vertical-canvas twins (Aitum Vertical) and separator scenes are not on the main canvas.
export function isMainCanvasScene(name: string): boolean {
  return !name.startsWith('V - ') && !/vertical/i.test(name) && !/^[-\s]+$/.test(name);
}

export function mainScenes(fixture: ObsFixture): FixtureScene[] {
  return fixture.scenes.filter((scene) => isMainCanvasScene(scene.name));
}

export function canvasOf(fixture: ObsFixture) {
  return {
    width: fixture.canvas[0] ?? 1920,
    height: fixture.canvas[1] ?? 1080,
  } as const satisfies Size;
}

// Audio sources draw nothing; a text source has no size in the collection, so it gets a typical line.
const TEXT_SIZE = { width: 400, height: 100 } as const satisfies Size;
const VIDEO_SIZE = { width: 1920, height: 1080 } as const satisfies Size;

// A size OBS reports below the editor's minimum (a browser source that never drew reports 1 x 1) is no size.
function knownSize(fixture: ObsFixture, name: string): Size | null {
  const [width, height] = fixture.sources.find((source) => source.name === name)?.size ?? [];

  return width !== undefined && height !== undefined && width >= MIN_SIZE && height >= MIN_SIZE
    ? { width, height }
    : null;
}

function sizeOf(fixture: ObsFixture, kind: string, name: string): Size | null {
  if (kind === 'scene')
    return canvasOf(fixture);

  const known = knownSize(fixture, name);

  if (known !== null)
    return known;

  if (AUDIO_KINDS.test(kind))
    return null;

  // A browser source with no size of its own is an overlay page: it covers the whole canvas.
  if (isBrowserSource(kind))
    return canvasOf(fixture);

  return kind.startsWith('text_')
    ? TEXT_SIZE
    : VIDEO_SIZE;
}

// How far the anchor sits into the box along one axis: OBS places the box by its alignment point.
function anchor(align: number, startBit: number, endBit: number, length: number): number {
  if (align & startBit)
    return 0;

  return align & endBit
    ? length
    : length / 2;
}

/**
 * The box an item covers on the canvas: its cropped size times its scale, or its bounds, placed by alignment.
 * An item OBS scaled to nothing keeps its zero size: OBS draws nothing for it, so the canvas draws nothing either.
 */
export function frameOf(item: FixtureItem, size: Size) {
  const [left = 0, top = 0, right = 0, bottom = 0] = item.crop;
  const bounded = item.boundsType !== 0 && item.boundsW > 1 && item.boundsH > 1;
  const width = bounded
    ? item.boundsW
    : (size.width - left - right) * item.scaleX;
  const height = bounded
    ? item.boundsH
    : (size.height - top - bottom) * item.scaleY;

  // OBS turns the box around its anchor; the canvas turns it around its top-left corner, so the corner moves to
  // where the turned anchor lands back on the item's position.
  const ax = anchor(item.align, 1, 2, width);
  const ay = anchor(item.align, 4, 8, height);
  const radians = (item.rotation * Math.PI) / 180;

  return {
    x: item.x - (ax * Math.cos(radians) - ay * Math.sin(radians)),
    y: item.y - (ax * Math.sin(radians) + ay * Math.cos(radians)),
    width,
    height,
    rotation: item.rotation,
    crop: {
      left,
      top,
      right,
      bottom,
    },
  } as const satisfies ObsFrame;
}

function kindOf(kind: string): ObsLayerKind {
  if (kind === 'scene' || kind === 'group')
    return kind;

  return 'source';
}

function itemKind(fixture: ObsFixture, item: FixtureItem): string {
  return item.kind ?? fixture.sources.find((source) => source.name === item.name)?.kind ?? '';
}

function filtersOf(fixture: ObsFixture, name: string): string[] {
  return fixture.sources.find((source) => source.name === name)?.filters ?? [];
}

function layerOf(
  fixture: ObsFixture,
  item: FixtureItem,
  id: string,
  widgetIdOf: WidgetMatch,
): ObsLayer {
  const kind = itemKind(fixture, item);
  const layerKind = kindOf(kind);
  const size = sizeOf(fixture, kind, item.name);

  return {
    id,
    name: item.name,
    kind: layerKind,
    inputKind: layerKind === 'source'
      ? kind
      : null,
    shown: item.visible,
    locked: item.locked,
    widgetId: isBrowserSource(kind)
      ? widgetIdOf(item.name, fixture.widgetIds?.[item.name] ?? null)
      : null,
    frame: size === null || layerKind === 'group'
      ? null
      : frameOf(item, size),
    filters: filtersOf(fixture, item.name),
    children: [],
  };
}

// A group item's transform is inside its group; the group's own move and scale put it on the canvas.
function inGroupOf(group: FixtureItem, child: FixtureItem) {
  return {
    ...child,
    x: group.x + child.x * group.scaleX,
    y: group.y + child.y * group.scaleY,
    scaleX: child.scaleX * group.scaleX,
    scaleY: child.scaleY * group.scaleY,
    boundsW: child.boundsW * group.scaleX,
    boundsH: child.boundsH * group.scaleY,
    rotation: child.rotation + group.rotation,
  } as const satisfies FixtureItem;
}

function groupContent(fixture: ObsFixture, name: string): FixtureItem[] {
  return fixture.groups.find((candidate) => candidate.name === name)?.items ?? [];
}

/**
 * One scene's layers in OBS order (top first). The collection also lists a group's items in the scene itself,
 * without a usable transform, so those entries give way to the group's own items under the group row.
 */
export function fixtureLayers(
  fixture: ObsFixture,
  sceneName: string,
  widgetIdOf: WidgetMatch = () => null,
): ObsLayer[] {
  const scene = fixture.scenes.find((candidate) => candidate.name === sceneName);

  if (!scene)
    return [];

  const groupItems = new Map<string, FixtureItem[]>(scene.items
    .filter((item) => item.kind === 'group')
    .map((group) => [group.name, groupContent(fixture, group.name)] as const));
  const inGroup = new Set<string>([...groupItems.values()].flat().map((child) => child.name));

  return [...scene.items]
    .reverse()
    .filter((item) => item.kind === 'group' || !inGroup.has(item.name))
    .map((item) => {
      const layer = layerOf(fixture, item, String(item.id), widgetIdOf);
      const children = groupItems.get(item.name);

      if (item.kind !== 'group' || children === undefined)
        return layer;

      return {
        ...layer,
        children: [...children]
          .reverse()
          .map((child) => layerOf(fixture, inGroupOf(item, child), `${item.id}.${child.id}`, widgetIdOf)),
      };
    });
}
