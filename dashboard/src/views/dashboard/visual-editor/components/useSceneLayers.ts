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

import { useManualRefHistory } from '@vueuse/core';
import { computed, ref, type ComputedRef, type Ref } from 'vue';

import type { ObsInput, ObsScene } from '@/api/obs';
import type { ObsSceneItem } from '@/api/obsSources';
import type { Widget } from '@/api/widgets';

import { captureLook, type CanvasLook } from './captureLook';
import type { CanvasSize } from '@/lib/canvas/box';
import { MIN_SIZE } from '@/lib/canvas/resize';
import { NO_PADDING, type Insets } from '@/lib/canvas/snap';

/** The OBS canvas the editor draws on. */
export const CANVAS = { width: 1920, height: 1080 } as const;

/** A canvas size in pixels. */
export type { CanvasSize };

// A scene item is a source, a nested scene, or a group. A group is a row that opens on its own items.
export type ObsLayerKind = 'source' | 'scene' | 'group';

/** Where an item sits on the canvas, from the scene collection; crop is in source pixels, already cut off. */
export type ObsFrame = Pick<Placement, 'x' | 'y' | 'width' | 'height' | 'rotation'> & { crop: Insets };

export type ObsLayer = {
  id: string;
  name: string;
  kind: ObsLayerKind;
  inputKind: string | null;
  shown: boolean;
  locked: boolean;
  // The bot widget this source shows. The overlay install names the browser source after the widget.
  widgetId: string | null;
  // The real box from the scene collection; null when unknown or when the item draws nothing (audio, group).
  frame: ObsFrame | null;
  // The filter kinds from the scene collection; null means ask OBS.
  filters: string[] | null;
  // A group's own items, top first.
  children: ObsLayer[];
};

/** Every layer and every group item, top first. */
export function flatLayers(layers: readonly ObsLayer[]): ObsLayer[] {
  return layers.flatMap((layer) => [layer, ...flatLayers(layer.children)]);
}

export type Mask = 'none' | 'rounded' | 'circle';

export const MASKS = ['none', 'rounded', 'circle'] as const satisfies readonly Mask[];

export type Placement = {
  x: number;
  y: number;
  width: number;
  height: number;
  // Degrees clockwise around the top-left corner, as OBS turns a top-left aligned item.
  rotation: number;
  // The widget's own space inside its box; snapping lines up these padded content edges too.
  padding: Insets;
  visible: boolean;
  // How a capture is cut and softened, as the OBS crop, a mask filter and a blur filter would.
  crop: Insets;
  mask: Mask;
  blur: number;
};

/**
 * OBS draws nothing for an item scaled to zero, and only an unseen speck for one scaled under the editor's minimum
 * both ways (kittE parks game captures at scale 0.0015), so the canvas skips both; the layers list still reaches them.
 */
export function isDrawn(box: Pick<Placement, 'width' | 'height'>): boolean {
  return box.width > 0 && box.height > 0 && (box.width >= MIN_SIZE || box.height >= MIN_SIZE);
}

export type CanvasItem = {
  // The placement key: a widget id, or `obs:` and the scene item id.
  id: string;
  name: string;
  selection: Selection;
  look: CanvasLook;
  start: Placement;
};

/** Where one widget lands after a drag. */
export type WidgetMove = {
  id: string;
  x: number;
  y: number;
};

export type Selection =
  | { type: 'widget'; id: string } |
  { type: 'obs'; id: string };

function kindOf(
  name: string,
  sceneNames: ReadonlySet<string>,
  inputs: ReadonlyMap<string, ObsInput>,
): ObsLayerKind {
  if (inputs.has(name))
    return 'source';

  return sceneNames.has(name)
    ? 'scene'
    : 'group';
}

function nameKey(name: string): string {
  return name.trim().toLowerCase();
}

/** Only a browser source can show a bot widget. */
export function isBrowserSource(inputKind: string | null | undefined): boolean {
  return inputKind === 'browser_source';
}

// A source the saved collection knows was already matched there, by the widget id in its address.
function liveWidgetId(
  saved: ObsLayer | undefined,
  name: string,
  widgetIdOf: WidgetMatch,
): string | null {
  return saved === undefined
    ? widgetIdOf(name)
    : saved.widgetId;
}

/** Finds the bot widget a browser source shows, by the source's name or by the widget id in its address. */
export type WidgetMatch = (name: string, addressId?: string | null) => string | null;

/**
 * The widget id in a browser source's overlay address decides; a source whose widget the channel no longer has
 * shows none. A source with no known address shows the widget it is named after, as the overlay install names it.
 */
export function widgetMatcher(widgets: readonly Widget[]): WidgetMatch {
  const ids = new Set<string>(widgets.map((widget) => widget.id));
  const byName = new Map<string, string>(
    widgets.map((widget) => [nameKey(widget.name), widget.id] as const),
  );

  return (name: string, addressId: string | null = null) => {
    if (addressId !== null)
      return ids.has(addressId)
        ? addressId
        : null;

    return byName.get(nameKey(name)) ?? null;
  };
}

/**
 * The one layer each widget draws in, by widget id. Two sources can show one widget (an old source name beside
 * the overlay install's), so the widget draws in the top shown source, else in the top source; the rest are boxes.
 */
export function widgetOwners(layers: readonly ObsLayer[]): Map<string, string> {
  const shownFirst = [...layers].sort((a, b) => Number(b.shown) - Number(a.shown));
  const owners = new Map<string, string>();

  for (const layer of shownFirst) {
    if (layer.widgetId !== null && !owners.has(layer.widgetId)) {
      owners.set(layer.widgetId, layer.id);
    }
  }

  return owners;
}

/**
 * The live OBS items of one scene in OBS order (top first). OBS sends no transforms and no group items, so each
 * item takes its box and its group items from the scene collection layer with the same name.
 */
export function useObsLayers(
  items: Ref<readonly ObsSceneItem[] | undefined>,
  scenes: Ref<readonly ObsScene[] | undefined>,
  inputs: Ref<readonly ObsInput[] | undefined>,
  widgets: Ref<readonly Widget[]>,
  collection: Ref<readonly ObsLayer[]>,
): ComputedRef<ObsLayer[]> {
  return computed<ObsLayer[]>(() => {
    const sceneNames = new Set<string>((scenes.value ?? []).map((scene) => scene.name));
    const inputMap = new Map<string, ObsInput>(
      (inputs.value ?? []).map((input) => [input.name, input] as const),
    );
    const widgetIdOf = widgetMatcher(widgets.value);
    const known = new Map<string, ObsLayer>(
      collection.value.map((layer) => [layer.name, layer] as const),
    );

    // OBS lists the top item first in the editor; the API answers bottom first.
    return [...(items.value ?? [])].reverse().map((item) => {
      const kind = kindOf(item.sourceName, sceneNames, inputMap);
      const saved = known.get(item.sourceName);
      const inputKind = inputMap.get(item.sourceName)?.kind ?? null;

      return {
        id: String(item.sceneItemId),
        name: item.sourceName,
        kind,
        inputKind,
        shown: item.enabled,
        locked: item.locked,
        widgetId: isBrowserSource(inputKind)
          ? liveWidgetId(saved, item.sourceName, widgetIdOf)
          : null,
        frame: saved?.frame ?? null,
        filters: null,
        children: saved?.children ?? [],
      } as const satisfies ObsLayer;
    });
  });
}

function sizeOf(widget: Widget) {
  const width = Number(widget.obsSetup?.width ?? CANVAS.width);
  const height = Number(widget.obsSetup?.height ?? CANVAS.height);

  return {
    width: width >= MIN_SIZE
      ? width
      : CANVAS.width,
    height: height >= MIN_SIZE
      ? height
      : CANVAS.height,
  } as const satisfies { width: number; height: number };
}

const UNCUT = {
  crop: NO_PADDING,
  mask: 'none',
  blur: 0,
} as const satisfies Pick<Placement, 'crop' | 'mask' | 'blur'>;

function boxOf(frame: ObsFrame) {
  return {
    x: frame.x,
    y: frame.y,
    width: frame.width,
    height: frame.height,
    rotation: frame.rotation,
  } as const satisfies Pick<Placement, 'x' | 'y' | 'width' | 'height' | 'rotation'>;
}

/** A bot widget on the canvas: where its scene layer sits, else at the top-left at its browser source size. */
export function widgetItem(widget: Widget, layer: ObsLayer | null = null) {
  const box = layer?.frame
    ? boxOf(layer.frame)
    : {
        x: 0,
        y: 0,
        rotation: 0,
        ...sizeOf(widget),
      };

  return {
    id: widget.id,
    name: widget.name,
    selection: { type: 'widget', id: widget.id },
    look: { type: 'widget', widget },
    start: {
      ...box,
      padding: NO_PADDING,
      visible: layer?.shown ?? widget.isEnabled,
      ...UNCUT,
    },
  } as const satisfies CanvasItem;
}

/** OBS input kinds that only make sound, so they draw nothing on the canvas. */
export const AUDIO_KINDS = /wasapi|coreaudio|audio_capture|pulse_|alsa_|jack_/;

// OBS sends no transforms yet, so each kind starts where it usually sits: a screen fills the canvas, a camera
// sits in the bottom-right corner, and any other source starts as a box stepped down the canvas.
function guessBox(look: CanvasLook, index: number, canvas: CanvasSize): Pick<Placement, 'x' | 'y' | 'width' | 'height'> {
  if (look.type === 'video' && look.sample === 'game')
    return {
      x: 0,
      y: 0,
      ...canvas,
    };

  if (look.type === 'video')
    return {
      x: canvas.width - 528,
      y: canvas.height - 318,
      width: 480,
      height: 270,
    };

  return {
    x: 64 + index * 32,
    y: 64 + index * 32,
    width: 640,
    height: 360,
  };
}

function startBox(layer: ObsLayer, look: CanvasLook, index: number, canvas: CanvasSize) {
  return layer.frame
    ? boxOf(layer.frame)
    : { ...guessBox(look, index, canvas), rotation: 0 };
}

/** An OBS source or nested scene on the canvas; a group, an audio source and a widget's source give none. */
export function obsItem(
  layer: ObsLayer,
  index: number,
  canvas: CanvasSize = CANVAS,
): CanvasItem | null {
  if (layer.kind === 'group' || layer.widgetId !== null || AUDIO_KINDS.test(layer.inputKind ?? ''))
    return null;

  const look = captureLook(layer.inputKind ?? '', layer.name);

  return {
    id: `obs:${layer.id}`,
    name: layer.name,
    selection: { type: 'obs', id: layer.id },
    look,
    start: {
      ...startBox(layer, look, index, canvas),
      padding: NO_PADDING,
      visible: layer.shown,
      ...UNCUT,
    },
  };
}

export type WidgetPlacements = {
  placementOf: (item: CanvasItem) => Placement;
  change: (id: string, patch: Partial<Placement>) => void;
  reset: (item: CanvasItem) => void;
  changed: (id: string) => boolean;
  link: (ids: readonly string[]) => void;
  unlink: (id: string) => void;
  groupOf: (id: string) => string[];
  commit: () => void;
  undo: () => void;
  redo: () => void;
};

// Undo steps kept per page.
const HISTORY_STEPS: number = 200;

// The prototype keeps every move in this page only: nothing goes to the bot or to OBS.
export function useWidgetPlacements() {
  const edits = ref<Record<string, Partial<Placement>>>({});
  // Every edit replaces the record, so a step keeps the record as it was without a copy.
  const history = useManualRefHistory(edits, { capacity: HISTORY_STEPS });

  /** Ends one undo step (a drag, a resize, an inspector change); an unchanged record adds none. */
  function commit(): void {
    if (history.last.value.snapshot !== edits.value) {
      history.commit();
    }
  }

  // Linked widgets move as one unit: each id points at the id of its unit.
  const links = ref<Record<string, string>>({});

  function link(ids: readonly string[]): void {
    const [first] = ids;

    if (ids.length < 2 || !first) return;

    const unit = links.value[first] ?? first;
    const next: Record<string, string> = { ...links.value };

    for (const id of ids) {
      const old = links.value[id];

      // A widget already in a unit brings its whole unit along.
      for (const [member, memberUnit] of Object.entries(links.value)) {
        if (old !== undefined && memberUnit === old) {
          next[member] = unit;
        }
      }

      next[id] = unit;
    }

    links.value = next;
  }

  function unlink(id: string): void {
    const unit = links.value[id];

    if (unit === undefined) return;

    links.value = Object.fromEntries(
      Object.entries(links.value).filter(([, memberUnit]) => memberUnit !== unit),
    );
  }

  function groupOf(id: string): string[] {
    const unit = links.value[id];

    if (unit === undefined)
      return [id];

    return Object.entries(links.value)
      .filter(([, memberUnit]) => memberUnit === unit)
      .map(([member]) => member);
  }

  function placementOf(item: CanvasItem) {
    return { ...item.start, ...edits.value[item.id] } as const satisfies Placement;
  }

  function change(id: string, patch: Partial<Placement>): void {
    edits.value = { ...edits.value, [id]: { ...edits.value[id], ...patch } };
  }

  function reset(item: CanvasItem): void {
    const next: Record<string, Partial<Placement>> = { ...edits.value };

    delete next[item.id];
    edits.value = next;
  }

  function changed(id: string): boolean {
    return edits.value[id] !== undefined;
  }

  return {
    placementOf,
    change,
    reset,
    changed,
    link,
    unlink,
    groupOf,
    commit,
    undo: history.undo,
    redo: history.redo,
  } as const satisfies WidgetPlacements;
}
