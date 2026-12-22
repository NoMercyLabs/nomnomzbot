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

// The shape of one drawn arrow: it leaves a message box at its edge, bends, and ends on the thing the box talks
// about (Stoney, 2026-12-22: "draw an arrow from A to B and have JavaScript or CSS do the calculation").

export type Box = {
  x: number;
  y: number;
  width: number;
  height: number;
};

// `from` and `to` are selectors inside the arrows' own stage. `bend` is how far the line bows out, as a share of its
// length: positive bows to the right of the direction it travels, negative to the left.
// `anchor` is where the line leaves and lands: 'center' leaves the box at the edge that faces the target and ends
// on the target's middle, for a small target; 'sides' runs between the two facing sides of boxes that lie side by
// side, and stops in front of the target, for a target with content of its own.
export type PointerAnchor = 'center' | 'sides';

export type PointerLink = {
  from: string;
  to: string;
  bend?: number;
  anchor?: PointerAnchor;
};

export type PointerShape = { line: string; head: string };

// The two strokes of the arrowhead, in px, and how wide they open.
const HEAD = 16;
const SPREAD = 0.5;

function centerOf(box: Box) {
  return { x: box.x + box.width / 2, y: box.y + box.height / 2 };
}

function spot(x: number, y: number) {
  return `${x.toFixed(1)} ${y.toFixed(1)}`;
}

type Spot = { x: number; y: number };

// The room between a box and the line's end, in px.
const GAP = 8;

// From the edge of the box that faces the target, to the target's middle.
function centerEnds(from: Box, to: Box): [Spot, Spot] | undefined {
  const origin = centerOf(from);
  const end = centerOf(to);
  const dx = end.x - origin.x;
  const dy = end.y - origin.y;
  // How far along the line to the target the box's own edge is.
  const reach = Math.min(
    from.width / 2 / Math.abs(dx),
    from.height / 2 / Math.abs(dy),
  );

  return reach < 1
    ? [{ x: origin.x + dx * reach, y: origin.y + dy * reach }, end]
    : undefined;
}

// Between the middles of the two facing sides, a gap clear of each box.
function sideEnds(from: Box, to: Box): [Spot, Spot] | undefined {
  const rightward = to.x >= from.x + from.width + GAP * 2;
  const leftward = to.x + to.width <= from.x - GAP * 2;

  if (!rightward && !leftward)
    return undefined;

  const start = rightward
    ? from.x + from.width + GAP
    : from.x - GAP;
  const end = rightward
    ? to.x - GAP
    : to.x + to.width + GAP;

  return [{ x: start, y: centerOf(from).y }, { x: end, y: centerOf(to).y }];
}

// Nothing to draw when the target lies inside the box itself, or over it.
export function pointerPath(
  from: Box,
  to: Box,
  bend = 0.2,
  anchor: PointerAnchor = 'center',
): PointerShape | undefined {
  const ends = anchor === 'sides'
    ? sideEnds(from, to)
    : centerEnds(from, to);

  if (!ends)
    return undefined;

  const [start, end] = ends;
  const control = {
    x: (start.x + end.x) / 2 - (end.y - start.y) * bend,
    y: (start.y + end.y) / 2 + (end.x - start.x) * bend,
  };
  const angle = Math.atan2(end.y - control.y, end.x - control.x);
  const wing = (turn: number) =>
    spot(end.x - HEAD * Math.cos(angle + turn), end.y - HEAD * Math.sin(angle + turn));

  return {
    line: `M ${spot(start.x, start.y)} Q ${spot(control.x, control.y)} ${spot(end.x, end.y)}`,
    head: `M ${wing(SPREAD)} L ${spot(end.x, end.y)} L ${wing(-SPREAD)}`,
  };
}
