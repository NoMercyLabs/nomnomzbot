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

// A box on a canvas, in canvas pixels: taken from anything that has one, the whole canvas as a snap target, its
// CSS place, and the room inside its padding.
import { NO_PADDING, type Box, type Insets, type SnapItem } from './snap';

export type CanvasSize = { width: number; height: number };

export function boxOf(placed: Box) {
  return {
    x: placed.x,
    y: placed.y,
    width: placed.width,
    height: placed.height,
  } as const satisfies Box;
}

/** The canvas itself: its edges and middle lines are what a box snaps to first. */
export function wholeCanvas(size: CanvasSize) {
  return {
    box: {
      x: 0,
      y: 0,
      width: size.width,
      height: size.height,
    },
    padding: NO_PADDING,
  } as const satisfies SnapItem;
}

export function boxPx(box: Box): Record<string, string> {
  return {
    left: `${box.x}px`,
    top: `${box.y}px`,
    width: `${box.width}px`,
    height: `${box.height}px`,
  };
}

/** The room inside a box's padding, where its content draws. */
export function insetBox(box: Box, padding: Insets) {
  return {
    x: box.x + padding.left,
    y: box.y + padding.top,
    width: Math.max(0, box.width - padding.left - padding.right),
    height: Math.max(0, box.height - padding.top - padding.bottom),
  } as const satisfies Box;
}
