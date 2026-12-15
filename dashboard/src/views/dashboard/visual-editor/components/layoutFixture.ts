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

// The live OBS scene layout in the shape of a saved scene collection, so live and saved setups draw the same way.
import type { ObsLayoutItem, ObsSceneLayout } from '@/api/obs';

import type { FixtureItem, FixtureScene, FixtureSource, ObsFixture } from './obsFixture';

// obs-websocket names the bounds type; the collection numbers it in the same order.
const BOUNDS_TYPES = [
  'OBS_BOUNDS_NONE',
  'OBS_BOUNDS_STRETCH',
  'OBS_BOUNDS_SCALE_INNER',
  'OBS_BOUNDS_SCALE_OUTER',
  'OBS_BOUNDS_SCALE_TO_WIDTH',
  'OBS_BOUNDS_SCALE_TO_HEIGHT',
  'OBS_BOUNDS_MAX_ONLY',
] as const;

function boundsTypeOf(name: string): number {
  return Math.max(0, BOUNDS_TYPES.indexOf(name as (typeof BOUNDS_TYPES)[number]));
}

// No input kind and no group means the item is a nested scene.
function kindOf(item: ObsLayoutItem): string {
  if (item.isGroup)
    return 'group';

  return item.inputKind ?? 'scene';
}

function itemOf(item: ObsLayoutItem) {
  const t = item.transform;

  return {
    id: Number(item.sceneItemId),
    name: item.sourceName,
    visible: item.enabled,
    locked: item.locked,
    x: Number(t.positionX),
    y: Number(t.positionY),
    scaleX: Number(t.scaleX),
    scaleY: Number(t.scaleY),
    rotation: Number(t.rotation),
    align: Number(t.alignment),
    boundsType: boundsTypeOf(t.boundsType),
    boundsAlign: Number(t.boundsAlignment),
    boundsW: Number(t.boundsWidth),
    boundsH: Number(t.boundsHeight),
    crop: [t.cropLeft, t.cropTop, t.cropRight, t.cropBottom].map(Number),
    kind: kindOf(item),
  } as const satisfies FixtureItem;
}

// The filter kinds OBS answers for the item; the saved collection fills in only for a bot that sends no list.
function filtersOf(item: ObsLayoutItem, saved: ObsFixture | null): string[] {
  if (item.filters)
    return item.filters.map((filter) => filter.kind);

  return saved?.sources.find((source) => source.name === item.sourceName)?.filters ?? [];
}

function sourceOf(item: ObsLayoutItem, saved: ObsFixture | null): FixtureSource {
  return {
    name: item.sourceName,
    kind: kindOf(item),
    filters: filtersOf(item, saved),
    color: item.color ?? null,
    size: [Number(item.transform.sourceWidth), Number(item.transform.sourceHeight)],
  };
}

function withChildren(items: readonly ObsLayoutItem[]): ObsLayoutItem[] {
  return items.flatMap((item) => [item, ...(item.children ?? [])]);
}

function groupsOf(layout: ObsSceneLayout): FixtureScene[] {
  const groups = layout.scenes
    .flatMap((scene) => scene.items)
    .filter((item) => item.isGroup);

  return groups.map((group) => ({
    name: group.sourceName,
    items: (group.children ?? []).map(itemOf),
  }));
}

function sourcesOf(layout: ObsSceneLayout, saved: ObsFixture | null): FixtureSource[] {
  const all = layout.scenes.flatMap((scene) => withChildren(scene.items));
  const byName = new Map<string, ObsLayoutItem>(
    all.map((item) => [item.sourceName, item] as const),
  );

  return [...byName.values()].map((item) => sourceOf(item, saved));
}

// OBS's answer decides the widget behind a browser source: a widget id it names wins, and its "none" drops a saved id
// (a source re-pointed or a widget deleted). A bot that does not answer widget ids leaves the saved ones as they are.
function widgetIdsOf(layout: ObsSceneLayout, saved: ObsFixture | null): Record<string, string> {
  const ids = new Map<string, string>(Object.entries(saved?.widgetIds ?? {}));
  const answered = layout.scenes
    .flatMap((scene) => withChildren(scene.items))
    .filter((item) => item.widgetId !== undefined);

  for (const item of answered) {
    if (item.widgetId) {
      ids.set(item.sourceName, item.widgetId);
    } else {
      ids.delete(item.sourceName);
    }
  }

  return Object.fromEntries(ids);
}

/**
 * The live layout as a collection. The filters are the ones the server sends for each item; a bot that sends none
 * leaves them to the saved collection when there is one.
 */
export function fixtureFromLayout(layout: ObsSceneLayout, saved: ObsFixture | null): ObsFixture {
  return {
    label: saved?.label ?? '',
    canvas: [Number(layout.canvas.width), Number(layout.canvas.height)],
    currentScene: layout.currentProgramScene ?? '',
    widgetIds: widgetIdsOf(layout, saved),
    sources: sourcesOf(layout, saved),
    groups: groupsOf(layout),
    scenes: layout.scenes.map((scene) => ({ name: scene.name, items: scene.items.map(itemOf) })),
  };
}
