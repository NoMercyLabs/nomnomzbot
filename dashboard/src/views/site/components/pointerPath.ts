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
export type PointerLink = {
  from: string;
  to: string;
  bend?: number;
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

// Nothing to draw when the target lies inside the box itself.
export function pointerPath(from: Box, to: Box, bend = 0.2): PointerShape | undefined {
  const origin = centerOf(from);
  const end = centerOf(to);
  const dx = end.x - origin.x;
  const dy = end.y - origin.y;
  // How far along the line to the target the box's own edge is.
  const reach = Math.min(
    from.width / 2 / Math.abs(dx),
    from.height / 2 / Math.abs(dy),
  );

  if (!(reach < 1)) {
    return undefined;
  }

  const start = { x: origin.x + dx * reach, y: origin.y + dy * reach };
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
