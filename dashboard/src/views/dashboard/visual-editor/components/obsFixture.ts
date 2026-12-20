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
import { anchor, boundsFitOf } from './sourceFit';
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
  // The alignment bits of the content inside the bounds box; a collection that never saved it centers.
  boundsAlign?: number;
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
  // The CSS color of a color source, as OBS answered it.
  color?: string | null;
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

// The scenes the editor leaves off the list; the page says how many.
export function hiddenSceneCount(fixture: ObsFixture): number {
  return fixture.scenes.length - mainScenes(fixture).length;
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

/**
 * Where the box's top-left corner sits from the anchor along one axis, before turning. OBS scales the source around
 * the anchor, so a negative scale (a flip) carries the picture to the other side of it.
 */
function cornerOffset(
  align: number,
  bits: readonly [number, number],
  length: number,
  scale: number,
): number {
  const [startBit, endBit] = bits;
  const at = anchor(align, startBit, endBit, length);

  return Math.min(-scale * at, scale * (length - at));
}

const HORIZONTAL = [1, 2] as const satisfies readonly [number, number];
const VERTICAL = [4, 8] as const satisfies readonly [number, number];

/**
 * The box an item covers on the canvas: its cropped size times its scale, or its bounds, placed by alignment.
 * An item OBS scaled to nothing keeps its zero size: OBS draws nothing for it, so the canvas draws nothing either.
 * A flipped item (a negative scale) keeps its absolute size and says so in `fit`, which also keeps the source's own
 * size, bounds type and crop for drawing the source inside the box.
 */
export function frameOf(item: FixtureItem, size: Size) {
  const [left = 0, top = 0, right = 0, bottom = 0] = item.crop;
  const bounded = item.boundsType !== 0 && item.boundsW > 1 && item.boundsH > 1;
  const cut = {
    width: size.width - left - right,
    height: size.height - top - bottom,
  } as const satisfies Size;
  const width = bounded
    ? item.boundsW
    : cut.width * Math.abs(item.scaleX);
  const height = bounded
    ? item.boundsH
    : cut.height * Math.abs(item.scaleY);

  // OBS turns the box around its anchor; the canvas turns it around its top-left corner, so the corner moves to
  // where the turned anchor lands back on the item's position. A bounded box is never flipped around its anchor.
  const offset = {
    x: bounded
      ? cornerOffset(item.align, HORIZONTAL, width, 1)
      : cornerOffset(item.align, HORIZONTAL, cut.width, item.scaleX),
    y: bounded
      ? cornerOffset(item.align, VERTICAL, height, 1)
      : cornerOffset(item.align, VERTICAL, cut.height, item.scaleY),
  } as const satisfies { x: number; y: number };
  const radians = (item.rotation * Math.PI) / 180;

  return {
    x: item.x + (offset.x * Math.cos(radians) - offset.y * Math.sin(radians)),
    y: item.y + (offset.x * Math.sin(radians) + offset.y * Math.cos(radians)),
    width,
    height,
    rotation: item.rotation,
    crop: {
      left,
      top,
      right,
      bottom,
    },
    fit: {
      size,
      crop: {
        left,
        top,
        right,
        bottom,
      },
      bounds: bounded
        ? boundsFitOf(item.boundsType)
        : 'stretch',
      align: item.boundsAlign ?? 0,
      mirrorX: item.scaleX < 0,
      mirrorY: item.scaleY < 0,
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

function colorOf(fixture: ObsFixture, name: string): string | null {
  return fixture.sources.find((source) => source.name === name)?.color ?? null;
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
    color: colorOf(fixture, item.name),
    children: [],
  };
}

type Placer = (item: FixtureItem) => FixtureItem;

const AS_IS: Placer = (item) => item;

// An item inside a group or a nested scene has its transform inside that container. The container's own box (its
// move, scale, alignment, crop, rotation and flip) puts the item on the canvas, and its visibility counts for it.
function placerOf(parent: FixtureItem, frame: ObsFrame, size: Size): Placer {
  const { crop, fit } = frame;
  const cut = {
    width: size.width - crop.left - crop.right,
    height: size.height - crop.top - crop.bottom,
  } as const satisfies Size;
  const scale = {
    x: cut.width > 0
      ? frame.width / cut.width
      : Math.abs(parent.scaleX),
    y: cut.height > 0
      ? frame.height / cut.height
      : Math.abs(parent.scaleY),
  } as const satisfies { x: number; y: number };
  const radians = (frame.rotation * Math.PI) / 180;
  const flip = {
    x: fit.mirrorX
      ? -1
      : 1,
    y: fit.mirrorY
      ? -1
      : 1,
  } as const satisfies { x: number; y: number };

  return (child) => {
    const u = child.x - crop.left;
    const v = child.y - crop.top;
    const lx = (fit.mirrorX
      ? cut.width - u
      : u) * scale.x;
    const ly = (fit.mirrorY
      ? cut.height - v
      : v) * scale.y;

    return {
      ...child,
      x: frame.x + (lx * Math.cos(radians) - ly * Math.sin(radians)),
      y: frame.y + (lx * Math.sin(radians) + ly * Math.cos(radians)),
      scaleX: child.scaleX * scale.x * flip.x,
      scaleY: child.scaleY * scale.y * flip.y,
      boundsW: child.boundsW * scale.x,
      boundsH: child.boundsH * scale.y,
      rotation: frame.rotation + child.rotation * flip.x * flip.y,
      visible: child.visible && parent.visible,
    };
  };
}

function groupContent(fixture: ObsFixture, name: string): FixtureItem[] {
  return fixture.groups.find((candidate) => candidate.name === name)?.items ?? [];
}

// A group has no size of its own in the collection when OBS never reported one: it spans its items.
function extentOf(fixture: ObsFixture, items: readonly FixtureItem[]) {
  const boxes = items.flatMap((child) => {
    const size = sizeOf(fixture, itemKind(fixture, child), child.name);

    return size === null
      ? []
      : [frameOf(child, size)];
  });

  return {
    width: Math.max(0, ...boxes.map((box) => box.x + box.width)),
    height: Math.max(0, ...boxes.map((box) => box.y + box.height)),
  } as const satisfies Size;
}

// The deepest a scene may hold a scene: past it, a nested scene stays a box.
const MAX_NESTING = 16;

// What a layer walk carries down into groups and nested scenes.
type Walk = {
  fixture: ObsFixture;
  widgetIdOf: WidgetMatch;
  // The scenes open above this item: a scene that holds itself, however deep, stays a box.
  scenes: readonly string[];
  depth: number;
};

// The items inside a group or a nested scene; null for anything else, and for a scene that must not open again.
function contentOf(walk: Walk, item: FixtureItem, kind: string): FixtureItem[] | null {
  const { fixture } = walk;

  if (kind === 'group')
    return groupContent(fixture, item.name);

  const open = kind === 'scene' && walk.depth < MAX_NESTING && !walk.scenes.includes(item.name);

  return open
    ? fixture.scenes.find((candidate) => candidate.name === item.name)?.items ?? null
    : null;
}

function layerWithContent(walk: Walk, item: FixtureItem, id: string) {
  const { fixture } = walk;
  const layer = layerOf(fixture, item, id, walk.widgetIdOf);
  const kind = itemKind(fixture, item);
  const content = contentOf(walk, item, kind);

  if (content === null)
    return layer;

  // A group is as big as its items when OBS reported nothing; a scene is as big as the canvas.
  const size = kind === 'scene'
    ? canvasOf(fixture)
    : knownSize(fixture, item.name) ?? extentOf(fixture, content);
  const inside: Walk = {
    ...walk,
    scenes: [...walk.scenes, item.name],
    depth: walk.depth + 1,
  };

  const place = placerOf(item, frameOf(item, size), size);

  return {
    ...layer,
    children: layersOf(inside, content, `${id}.`, place),
  } as const satisfies ObsLayer;
}

/**
 * Items in OBS order (top first). The collection also lists a group's items in the scene itself, without a usable
 * transform, so an entry with the id of a group's item gives way to the group's own items under the group row.
 */
function layersOf(
  walk: Walk,
  items: readonly FixtureItem[],
  prefix: string,
  place: Placer,
): ObsLayer[] {
  const memberIds = new Set<number>(items
    .filter((item) => itemKind(walk.fixture, item) === 'group')
    .flatMap((group) => groupContent(walk.fixture, group.name))
    .map((member) => member.id));

  return [...items]
    .reverse()
    .filter((item) => itemKind(walk.fixture, item) === 'group' || !memberIds.has(item.id))
    .map((item) => layerWithContent(walk, place(item), `${prefix}${item.id}`));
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

  const walk: Walk = {
    fixture,
    widgetIdOf,
    scenes: [sceneName],
    depth: 0,
  };

  return layersOf(walk, scene.items, '', AS_IS);
}
