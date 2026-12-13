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

// Which widget a canvas click means. A small widget on top of a big one must stay reachable, so the smallest box
// under the pointer wins, and a click on the selected widget that does not drag steps to the next bigger one.
import type { Box } from './snap';

export type PickBox = {
  id: string;
  box: Box;
};

export type Point = {
  x: number;
  y: number;
};

function contains(box: Box, point: Point): boolean {
  const inX = point.x >= box.x && point.x <= box.x + box.width;
  const inY = point.y >= box.y && point.y <= box.y + box.height;

  return inX && inY;
}

function area(box: Box): number {
  return box.width * box.height;
}

/** The ids under the point, smallest box first; equal sizes keep the top one (the last painted) first. */
export function hitsAt(items: readonly PickBox[], point: Point): string[] {
  return items
    .map((item, order) => ({ item, order }))
    .filter(({ item }) => contains(item.box, point))
    .sort((a, b) => area(a.item.box) - area(b.item.box) || b.order - a.order)
    .map(({ item }) => item.id);
}

/** The widget a press grabs: the selected one when it is under the pointer, so it can be dragged, else the smallest. */
export function grabbed(hits: readonly string[], selected: string | null): string | null {
  return selected !== null && hits.includes(selected)
    ? selected
    : hits[0] ?? null;
}

/** The widget after a click that did not drag the selected one: the next bigger box, round to the smallest. */
export function nextHit(hits: readonly string[], selected: string): string {
  const index = hits.indexOf(selected);

  return hits[(index + 1) % hits.length] ?? selected;
}
