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

// How an OBS source fills its box: the source keeps its own pixel size, and one scale, one offset and one cut
// (crop) put it inside the box the way OBS does. A widget page therefore runs at its real size.
import type { CanvasSize } from '@/lib/canvas/box';
import type { Box, Insets } from '@/lib/canvas/snap';

/** The OBS bounds types: none and stretch fill the box; the rest keep the aspect ratio. */
export type BoundsFit = 'stretch' | 'inner' | 'outer' | 'width' | 'height' | 'max';

// OBS numbers the bounds types in this order; "none" fills its (scaled) box like stretch.
const BOUNDS_FITS = [
  'stretch',
  'stretch',
  'inner',
  'outer',
  'width',
  'height',
  'max',
] as const satisfies readonly BoundsFit[];

export function boundsFitOf(type: number): BoundsFit {
  return BOUNDS_FITS[type] ?? 'stretch';
}

export type SourceFit = {
  // The source's own pixel size, before any crop.
  size: CanvasSize;
  // Source pixels cut off each side.
  crop: Insets;
  bounds: BoundsFit;
  // OBS alignment bits of the bounds: 1 left, 2 right, 4 top, 8 bottom; no bit on an axis is the center.
  align: number;
  mirrorX: boolean;
  mirrorY: boolean;
};

/** How far the anchor sits into a length: OBS places things by their alignment bits. */
export function anchor(align: number, startBit: number, endBit: number, length: number): number {
  if (align & startBit)
    return 0;

  return align & endBit
    ? length
    : length / 2;
}

/** Where the source sits in its box, in the box's own pixels; the scale is negative on a mirrored axis. */
export type ContentLayout = {
  x: number;
  y: number;
  scaleX: number;
  scaleY: number;
  // The source's own size: the page or picture runs at this size, the scale shrinks it into the box.
  width: number;
  height: number;
  // What the crop cuts, in source pixels.
  clip: Insets;
};

type Scale = { x: number; y: number };

function scaleOf(box: CanvasSize, visible: CanvasSize, bounds: BoundsFit) {
  const wide = box.width / visible.width;
  const high = box.height / visible.height;

  switch (bounds) {
    case 'stretch':
      return { x: wide, y: high } as const satisfies Scale;
    case 'outer':
      return { x: Math.max(wide, high), y: Math.max(wide, high) } as const satisfies Scale;
    case 'width':
      return { x: wide, y: wide } as const satisfies Scale;
    case 'height':
      return { x: high, y: high } as const satisfies Scale;

    case 'max': {
      const down = visible.width > box.width || visible.height > box.height
        ? Math.min(wide, high)
        : 1;

      return { x: down, y: down } as const satisfies Scale;
    }

    default:
      return { x: Math.min(wide, high), y: Math.min(wide, high) } as const satisfies Scale;
  }
}

// Mirrored, the source flips as a whole, cut included, so its left edge ends at the box's right edge.
function offsetOf(
  start: number,
  visible: number,
  cut: number,
  scale: number,
  mirror: boolean,
): number {
  return mirror
    ? start + (visible + cut) * scale
    : start - cut * scale;
}

/** The scale, offset and cut that draw a source of `fit.size` in a box; null when the crop leaves nothing. */
export function contentLayout(box: CanvasSize, fit: SourceFit): ContentLayout | null {
  const { size, crop } = fit;
  const visible = {
    width: size.width - crop.left - crop.right,
    height: size.height - crop.top - crop.bottom,
  } as const satisfies CanvasSize;

  if (visible.width <= 0 || visible.height <= 0)
    return null;

  const scale = scaleOf(box, visible, fit.bounds);
  const startX = anchor(fit.align, 1, 2, box.width - visible.width * scale.x);
  const startY = anchor(fit.align, 4, 8, box.height - visible.height * scale.y);
  const x = offsetOf(startX, visible.width, crop.left, scale.x, fit.mirrorX);
  const y = offsetOf(startY, visible.height, crop.top, scale.y, fit.mirrorY);

  return {
    x,
    y,
    scaleX: fit.mirrorX
      ? -scale.x
      : scale.x,
    scaleY: fit.mirrorY
      ? -scale.y
      : scale.y,
    width: size.width,
    height: size.height,
    clip: crop,
  };
}

/** A rect in the source's own pixels (where a widget page paints) as a rect in the box's pixels. */
export function rectInBox(rect: Box, layout: ContentLayout) {
  const left = layout.x + rect.x * layout.scaleX;
  const top = layout.y + rect.y * layout.scaleY;
  const width = rect.width * Math.abs(layout.scaleX);
  const height = rect.height * Math.abs(layout.scaleY);

  return {
    x: layout.scaleX < 0
      ? left - width
      : left,
    y: layout.scaleY < 0
      ? top - height
      : top,
    width,
    height,
  } as const satisfies Box;
}

const WHOLE_BOX = {
  position: 'absolute',
  left: '0',
  top: '0',
  width: '100%',
  height: '100%',
} as const satisfies Record<string, string>;

/** The CSS of the layer a source draws on: its own size, scaled and cut into the box; the whole box with no fit. */
export function contentStyle(
  box: CanvasSize,
  fit: SourceFit | null | undefined,
): Record<string, string> {
  const layout = fit
    ? contentLayout(box, fit)
    : null;

  if (layout === null)
    return WHOLE_BOX;

  const { clip } = layout;

  return {
    position: 'absolute',
    left: '0',
    top: '0',
    width: `${layout.width}px`,
    height: `${layout.height}px`,
    transformOrigin: '0 0',
    transform: `translate(${layout.x}px, ${layout.y}px) scale(${layout.scaleX}, ${layout.scaleY})`,
    clipPath: `inset(${clip.top}px ${clip.right}px ${clip.bottom}px ${clip.left}px)`,
  };
}
