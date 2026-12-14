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

// The resize handles of the selected canvas item: what a handle drag makes of the box. The side opposite the handle
// stays in place; a corner keeps the aspect ratio unless freed (Shift), and the moving edges snap like a drag does.
import { closestLine, guideFor, NO_PADDING, type Box, type Guide, type Match, type SnapItem } from './snap';

export type Handle = 'n' | 'ne' | 'e' | 'se' | 's' | 'sw' | 'w' | 'nw';

export const HANDLES = ['nw', 'n', 'ne', 'e', 'se', 's', 'sw', 'w'] as const satisfies readonly Handle[];

/** The pointer a handle shows: it points the way the handle pulls. */
export const HANDLE_CURSORS = {
  n: 'ns-resize',
  s: 'ns-resize',
  e: 'ew-resize',
  w: 'ew-resize',
  ne: 'nesw-resize',
  sw: 'nesw-resize',
  nw: 'nwse-resize',
  se: 'nwse-resize',
} as const satisfies Record<Handle, string>;

/** The smallest box a resize leaves, in canvas pixels. */
export const MIN_SIZE: number = 8;

type Direction = -1 | 0 | 1;

type Sides = { x: Direction; y: Direction };

// Which sides a handle moves: -1 the left or top side, 1 the right or bottom side, 0 neither.
const SIDES = {
  n: { x: 0, y: -1 },
  ne: { x: 1, y: -1 },
  e: { x: 1, y: 0 },
  se: { x: 1, y: 1 },
  s: { x: 0, y: 1 },
  sw: { x: -1, y: 1 },
  w: { x: -1, y: 0 },
  nw: { x: -1, y: -1 },
} as const satisfies Record<Handle, Sides>;

/** Where a handle sits: on its corner, or in the middle of its edge. */
export function handlePoint(box: Box, handle: Handle) {
  const sides = SIDES[handle];

  return {
    x: box.x + box.width * (sides.x + 1) / 2,
    y: box.y + box.height * (sides.y + 1) / 2,
  } as const satisfies { x: number; y: number };
}

export function isCorner(handle: Handle): boolean {
  const sides = SIDES[handle];

  return sides.x !== 0 && sides.y !== 0;
}

type Size = { width: number; height: number };

// The box of this size, with the side opposite the handle where it started.
function anchored(start: Box, handle: Handle, size: Size) {
  const sides = SIDES[handle];
  const width = Math.round(size.width);
  const height = Math.round(size.height);

  return {
    x: sides.x === -1
      ? start.x + start.width - width
      : start.x,
    y: sides.y === -1
      ? start.y + start.height - height
      : start.y,
    width,
    height,
  } as const satisfies Box;
}

// The larger of the two scale changes drives a locked corner, so the box follows the pointer's main direction.
function lockedSize(start: Box, size: Size) {
  const scaleX = size.width / start.width;
  const scaleY = size.height / start.height;
  const driven = Math.abs(scaleX - 1) >= Math.abs(scaleY - 1)
    ? scaleX
    : scaleY;
  const scale = Math.max(driven, MIN_SIZE / start.width, MIN_SIZE / start.height);

  return { width: start.width * scale, height: start.height * scale } as const satisfies Size;
}

function rawSize(start: Box, handle: Handle, dx: number, dy: number) {
  const sides = SIDES[handle];

  return {
    width: start.width + sides.x * dx,
    height: start.height + sides.y * dy,
  } as const satisfies Size;
}

function minimal(size: Size) {
  return {
    width: Math.max(MIN_SIZE, size.width),
    height: Math.max(MIN_SIZE, size.height),
  } as const satisfies Size;
}

function sizeAfter(start: Box, handle: Handle, size: Size, keepAspect: boolean): Size {
  return keepAspect && isCorner(handle)
    ? lockedSize(start, size)
    : minimal(size);
}

/** The box after a handle moved `dx`/`dy` canvas pixels from where the drag started. */
export function resizeBox(
  start: Box,
  handle: Handle,
  dx: number,
  dy: number,
  keepAspect: boolean,
): Box {
  const size = sizeAfter(start, handle, rawSize(start, handle, dx, dy), keepAspect);

  return anchored(start, handle, size);
}

export type ResizeRequest = {
  start: Box;
  handle: Handle;
  dx: number;
  dy: number;
  keepAspect: boolean;
  targets: readonly SnapItem[];
  threshold: number;
};

export type ResizeResult = { box: Box; guides: Guide[] };

// The moving edge on one axis, or null when the handle does not move that axis.
function movingEdge(box: Box, direction: Direction, axis: 'x' | 'y'): number | null {
  const start = axis === 'x'
    ? box.x
    : box.y;
  const length = axis === 'x'
    ? box.width
    : box.height;

  if (direction === 0)
    return null;

  return direction === 1
    ? start + length
    : start;
}

function snapEdge(box: Box, direction: Direction, axis: 'x' | 'y', request: ResizeRequest): Match | null {
  const edge = movingEdge(box, direction, axis);
  const length = axis === 'x'
    ? box.width
    : box.height;

  // A box held at the floor does not snap: a nearby line must not pull it above the minimum.
  return edge === null || length <= MIN_SIZE
    ? null
    : closestLine([edge], request.targets, axis, request.threshold);
}

// The size after snapping, and the snaps that set it.
type Snapped = {
  size: Size;
  onX: Match | null;
  onY: Match | null;
};

// A locked corner snaps on one axis only, the horizontal one first; the other side follows the ratio.
function lockedSnap(raw: Box, request: ResizeRequest, onX: Match | null, onY: Match | null) {
  const sides = SIDES[request.handle];
  const ratio = request.start.width / request.start.height;

  if (onX) {
    const width = raw.width + sides.x * onX.delta;

    return {
      size: { width, height: width / ratio },
      onX,
      onY: null,
    } as const satisfies Snapped;
  }

  if (onY) {
    const height = raw.height + sides.y * onY.delta;

    return {
      size: { width: height * ratio, height },
      onX: null,
      onY,
    } as const satisfies Snapped;
  }

  return {
    size: raw,
    onX: null,
    onY: null,
  } as const satisfies Snapped;
}

function freeSnap(raw: Box, request: ResizeRequest, onX: Match | null, onY: Match | null) {
  const sides = SIDES[request.handle];
  const size = {
    width: raw.width + sides.x * (onX?.delta ?? 0),
    height: raw.height + sides.y * (onY?.delta ?? 0),
  } as const satisfies Size;

  return {
    size: minimal(size),
    onX,
    onY,
  } as const satisfies Snapped;
}

/** The resized box with its moving edges snapped to the targets' lines, and the guides to draw. */
export function snapResize(request: ResizeRequest) {
  const { start, handle, dx, dy, keepAspect } = request;
  const raw = resizeBox(start, handle, dx, dy, keepAspect);
  const sides = SIDES[handle];
  const onX = snapEdge(raw, sides.x, 'x', request);
  const onY = snapEdge(raw, sides.y, 'y', request);
  const snapped = keepAspect && isCorner(handle)
    ? lockedSnap(raw, request, onX, onY)
    : freeSnap(raw, request, onX, onY);
  const box = anchored(start, handle, snapped.size);
  const placed = { box, padding: NO_PADDING } as const satisfies SnapItem;
  const guides: Guide[] = [];

  if (snapped.onX) {
    guides.push(guideFor('x', snapped.onX, placed));
  }

  if (snapped.onY) {
    guides.push(guideFor('y', snapped.onY, placed));
  }

  return { box, guides } as const satisfies ResizeResult;
}
