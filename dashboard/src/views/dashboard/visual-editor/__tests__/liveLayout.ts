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

import type { ObsItemTransform, ObsLayoutItem, ObsSceneLayout } from '@/api/obs';

const transform = (positionX: number): ObsItemTransform => ({
  positionX,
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
  sourceWidth: 400,
  sourceHeight: 300,
  width: 400,
  height: 300,
});

const browserSource = (
  sceneItemId: number,
  sourceName: string,
  positionX: number,
  widgetId: string | null,
): ObsLayoutItem => ({
  sceneItemId,
  sourceName,
  inputKind: 'browser_source',
  isGroup: false,
  enabled: true,
  locked: false,
  blendMode: 'OBS_BLEND_NORMAL',
  transform: transform(positionX),
  children: null,
  widgetId,
});

// One scene of a made-up channel with two browser sources, each showing the given widget.
export const layoutShowing = (widgetId: string | null): ObsSceneLayout => ({
  canvas: { width: 1920, height: 1080 },
  currentProgramScene: 'Main',
  scenes: [
    {
      name: 'Main',
      items: [browserSource(1, 'Alert A', 100, widgetId), browserSource(2, 'Alert B', 900, widgetId)],
    },
    { name: 'Vertical Main', items: [] },
  ],
});
