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

import type { PreviewArea } from '../preview/previewAreas';

/**
 * A widget floating on one dashboard screen. Every section places its own widgets for its own screen's empty space
 * (Stoney, 2026-12-09: "all floating widgets are controlled by one input value, this is bad").
 */
export type PlacedWidget = {
  /** The picture: a widget key, with its look after a dash (`chat_box-print`); no dash is the sticker look. */
  name: string;
  /** Tailwind classes for its position, size and tilt on this screen, per width. */
  place: string;
  /** A scene from src/widget-demo/scenes.ts: the widget then runs live on those events instead of as a picture. */
  scene?: string;
};

/** One card of the lineup (FeatureLineup): a dashboard page, the look of its sticker, its tilt and its widgets. */
export type LineupCan = {
  area: PreviewArea;
  look: 'print' | 'sticker' | 'ink';
  tilt: number;
  widgets: PlacedWidget[];
};
