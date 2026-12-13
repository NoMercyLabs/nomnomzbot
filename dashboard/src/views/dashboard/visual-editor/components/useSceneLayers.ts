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

import { computed, ref, type ComputedRef, type Ref } from 'vue';

import type { ObsInput, ObsScene } from '@/api/obs';
import type { ObsSceneItem } from '@/api/obsSources';
import type { Widget } from '@/api/widgets';

import { NO_PADDING, type Insets } from './snap';

/** The OBS canvas the editor draws on. */
export const CANVAS = { width: 1920, height: 1080 } as const;

// A scene item is a source, a nested scene, or a group. OBS lists groups apart from inputs and scenes,
// and the bot cannot read a group's items yet, so a group shows as one locked row.
export type ObsLayerKind = 'source' | 'scene' | 'group';

export type ObsLayer = {
  id: string;
  name: string;
  kind: ObsLayerKind;
  inputKind: string | null;
  shown: boolean;
  locked: boolean;
  // The bot widget this source shows. The overlay install names the browser source after the widget.
  widgetId: string | null;
};

export type Mask = 'none' | 'rounded' | 'circle';

export const MASKS = ['none', 'rounded', 'circle'] as const satisfies readonly Mask[];

export type Placement = {
  x: number;
  y: number;
  width: number;
  height: number;
  // The widget's own space inside its box; snapping lines up these padded content edges too.
  padding: Insets;
  visible: boolean;
  // How a capture is cut and softened, as the OBS crop, a mask filter and a blur filter would.
  crop: Insets;
  mask: Mask;
  blur: number;
};

/** The looping test video a capture source shows on the canvas; the real capture never reaches the dashboard. */
export type CaptureSample = 'game' | 'camera';

/** What a canvas item draws: a bot widget, a stand-in video for a capture, or a named box for other sources. */
export type CanvasLook =
  | { type: 'widget'; widget: Widget } |
  { type: 'video'; sample: CaptureSample } |
  { type: 'poster'; kind: 'browser' | 'other' };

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

/** The OBS items of one scene in OBS order (top first), each named as a source, a nested scene or a group. */
export function useObsLayers(
  items: Ref<readonly ObsSceneItem[] | undefined>,
  scenes: Ref<readonly ObsScene[] | undefined>,
  inputs: Ref<readonly ObsInput[] | undefined>,
  widgets: Ref<readonly Widget[]>,
): ComputedRef<ObsLayer[]> {
  return computed<ObsLayer[]>(() => {
    const sceneNames = new Set<string>((scenes.value ?? []).map((scene) => scene.name));
    const inputMap = new Map<string, ObsInput>(
      (inputs.value ?? []).map((input) => [input.name, input] as const),
    );
    const widgetIds = new Map<string, string>(
      widgets.value.map((widget) => [nameKey(widget.name), widget.id] as const),
    );

    // OBS lists the top item first in the editor; the API answers bottom first.
    return [...(items.value ?? [])].reverse().map((item) => {
      const kind = kindOf(item.sourceName, sceneNames, inputMap);

      return {
        id: String(item.sceneItemId),
        name: item.sourceName,
        kind,
        inputKind: inputMap.get(item.sourceName)?.kind ?? null,
        shown: item.enabled,
        locked: item.locked,
        widgetId: kind === 'source'
          ? widgetIds.get(nameKey(item.sourceName)) ?? null
          : null,
      } as const satisfies ObsLayer;
    });
  });
}

function sizeOf(widget: Widget) {
  const width = Number(widget.obsSetup?.width ?? CANVAS.width);
  const height = Number(widget.obsSetup?.height ?? CANVAS.height);

  return {
    width: width > 0
      ? width
      : CANVAS.width,
    height: height > 0
      ? height
      : CANVAS.height,
  } as const satisfies { width: number; height: number };
}

const UNCUT = {
  crop: NO_PADDING,
  mask: 'none',
  blur: 0,
} as const satisfies Pick<Placement, 'crop' | 'mask' | 'blur'>;

/** A bot widget on the canvas, at its OBS browser source size. */
export function widgetItem(widget: Widget): CanvasItem {
  return {
    id: widget.id,
    name: widget.name,
    selection: { type: 'widget', id: widget.id },
    look: { type: 'widget', widget },
    start: {
      x: 0,
      y: 0,
      ...sizeOf(widget),
      padding: NO_PADDING,
      visible: widget.isEnabled,
      ...UNCUT,
    },
  };
}

// OBS input kinds per platform: Windows, macOS and Linux each name their captures differently.
const CAMERA_KINDS = /dshow_input|av_capture|avcapture|v4l2|ffmpeg_source|vlc_source/;
const SCREEN_KINDS = /game_capture|window_capture|monitor_capture|display_capture|screen_capture|xshm|xcomposite|pipewire/;

function lookOf(layer: ObsLayer) {
  const kind = layer.inputKind ?? '';

  if (CAMERA_KINDS.test(kind))
    return { type: 'video', sample: 'camera' } as const satisfies CanvasLook;

  if (SCREEN_KINDS.test(kind))
    return { type: 'video', sample: 'game' } as const satisfies CanvasLook;

  // A browser source never loads here: its page may be this bot's own overlay, which would draw itself again.
  return {
    type: 'poster',
    kind: kind === 'browser_source'
      ? 'browser'
      : 'other',
  } as const satisfies CanvasLook;
}

// OBS sends no transforms yet, so each kind starts where it usually sits: a screen fills the canvas, a camera
// sits in the bottom-right corner, and any other source starts as a box stepped down the canvas.
function startBox(look: CanvasLook, index: number): Pick<Placement, 'x' | 'y' | 'width' | 'height'> {
  if (look.type === 'video' && look.sample === 'game')
    return {
      x: 0,
      y: 0,
      ...CANVAS,
    };

  if (look.type === 'video')
    return {
      x: CANVAS.width - 528,
      y: CANVAS.height - 318,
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

/** An OBS source or nested scene on the canvas; a group and a widget's own source give none. */
export function obsItem(layer: ObsLayer, index: number): CanvasItem | null {
  if (layer.kind === 'group' || layer.widgetId !== null)
    return null;

  const look = lookOf(layer);

  return {
    id: `obs:${layer.id}`,
    name: layer.name,
    selection: { type: 'obs', id: layer.id },
    look,
    start: {
      ...startBox(look, index),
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
};

// The prototype keeps every move in this page only: nothing goes to the bot or to OBS.
export function useWidgetPlacements() {
  const edits = ref<Record<string, Partial<Placement>>>({});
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
  } as const satisfies WidgetPlacements;
}
