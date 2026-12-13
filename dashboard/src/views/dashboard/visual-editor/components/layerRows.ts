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

import type { Component } from 'vue';
import PictureInPicture from '~icons/nnz/picture-in-picture';

import type { Widget } from '@/api/widgets';
import { overlayKind } from '@/views/dashboard/overlays/components/overlayKind';

import type { ObsLayer } from './useSceneLayers';

/** The look of every clickable row in the layers list. */
export const ROW_CLASS =
  'flex min-h-9 min-w-0 flex-1 items-center gap-2 rounded-md px-2 py-1.5 text-left text-sm text-muted-foreground ' +
  'transition-colors outline-none hover:bg-muted hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring ' +
  'aria-[current=true]:bg-muted aria-[current=true]:text-foreground';

export function widgetIcon(widget: Widget): Component {
  return overlayKind(widget.eventSubscriptions).icon ?? PictureInPicture;
}

/** One row in the layers list: a bot widget, or an OBS layer (a group row opens on its own rows). */
export type LayerRowData =
  | {
    type: 'widget';
    key: string;
    widget: Widget;
  } |
  {
    type: 'obs';
    key: string;
    layer: ObsLayer;
  };

export function addedRow(widget: Widget) {
  return {
    type: 'widget',
    key: `added-${widget.id}`,
    widget,
  } as const satisfies LayerRowData;
}

/** A scene layer shows as its bot widget when it is one, else as the OBS layer. */
export function layerRow(layer: ObsLayer, widgetById: ReadonlyMap<string, Widget>) {
  const widget = layer.widgetId === null
    ? undefined
    : widgetById.get(layer.widgetId);

  return widget
    ? {
      type: 'widget',
      key: layer.id,
      widget,
    } as const satisfies LayerRowData
    : {
      type: 'obs',
      key: layer.id,
      layer,
    } as const satisfies LayerRowData;
}
