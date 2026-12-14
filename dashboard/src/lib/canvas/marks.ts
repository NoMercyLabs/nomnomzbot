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

// The marks drawn over a canvas, in canvas pixels: a resize handle, a snap guide and the gap label on it. Sizes
// come in already scaled (useCanvasView's screen units), so a mark keeps its screen size at any zoom.
import { HANDLE_CURSORS, handlePoint, type Handle } from './resize';
import type { Box, Guide } from './snap';

export function handleStyle(
  box: Box,
  handle: Handle,
  size: number,
  border: string,
): Record<string, string> {
  const point = handlePoint(box, handle);

  return {
    left: `${point.x - size / 2}px`,
    top: `${point.y - size / 2}px`,
    width: `${size}px`,
    height: `${size}px`,
    borderWidth: border,
    cursor: HANDLE_CURSORS[handle],
  };
}

export function guideStyle(guide: Guide, thickness: string): Record<string, string> {
  return guide.axis === 'x'
    ? {
        left: `${guide.position}px`,
        top: `${guide.from}px`,
        height: `${guide.to - guide.from}px`,
        width: thickness,
      }
    : {
        top: `${guide.position}px`,
        left: `${guide.from}px`,
        width: `${guide.to - guide.from}px`,
        height: thickness,
      };
}

export function gapStyle(guide: Guide, fontSize: string): Record<string, string> {
  const place: Record<string, string> = guide.axis === 'x'
    ? { left: `${guide.position}px`, top: `${guide.gapAt}px` }
    : { top: `${guide.position}px`, left: `${guide.gapAt}px` };

  return { ...place, fontSize };
}
