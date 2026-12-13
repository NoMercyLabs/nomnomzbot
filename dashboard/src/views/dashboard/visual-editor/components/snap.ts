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

export type Box = {
  x: number;
  y: number;
  width: number;
  height: number;
};

export type Insets = {
  top: number;
  right: number;
  bottom: number;
  left: number;
};

/** A box with its padding: the padded content box sits inside the outer box. */
export type SnapItem = { box: Box; padding: Insets };

export type Axis = 'x' | 'y';

/** A snap line: `position` on `axis`, drawn from `from` to `to` on the other axis. */
export type Guide = {
  axis: Axis;
  position: number;
  from: number;
  to: number;
  // The space between the two padded content boxes when they sit side by side; null when they line up.
  gap: number | null;
  // Where the gap label goes, on the other axis.
  gapAt: number;
};

export type SnapResult = {
  dx: number;
  dy: number;
  guides: Guide[];
};

export const NO_PADDING = {
  top: 0,
  right: 0,
  bottom: 0,
  left: 0,
} as const satisfies Insets;

type Span = {
  start: number;
  end: number;
  padStart: number;
  padEnd: number;
};

function spanOf(item: SnapItem, axis: Axis) {
  return axis === 'x'
    ? {
      start: item.box.x,
      end: item.box.x + item.box.width,
      padStart: item.padding.left,
      padEnd: item.padding.right,
    } as const satisfies Span
    : {
      start: item.box.y,
      end: item.box.y + item.box.height,
      padStart: item.padding.top,
      padEnd: item.padding.bottom,
    } as const satisfies Span;
}

// Every line of a span that can snap: both outer edges, the center, both padded content edges.
function linesOf(span: Span): number[] {
  return [
    span.start,
    (span.start + span.end) / 2,
    span.end,
    span.start + span.padStart,
    span.end - span.padEnd,
  ];
}

/** The nearest target line within the threshold: `delta` moves the own line onto it. */
export type Match = {
  delta: number;
  position: number;
  target: SnapItem;
};

/** The target line nearest to any of the own lines on this axis, within the threshold. */
export function closestLine(
  owns: readonly number[],
  targets: readonly SnapItem[],
  axis: Axis,
  threshold: number,
): Match | null {
  let best: Match | null = null;

  for (const target of targets) {
    for (const line of linesOf(spanOf(target, axis))) {
      for (const own of owns) {
        const delta = line - own;

        const closer: boolean = best === null || Math.abs(delta) < Math.abs(best.delta);

        if (Math.abs(delta) <= threshold && closer) {
          best = {
            delta,
            position: line,
            target,
          };
        }
      }
    }
  }

  return best;
}

// Side by side on this axis: the space between the content boxes (paddings count as part of the gap).
function contentGap(moving: Span, target: Span): number | null {
  if (moving.start >= target.end)
    return moving.start + moving.padStart - (target.end - target.padEnd);

  if (moving.end <= target.start)
    return target.start + target.padStart - (moving.end - moving.padEnd);

  return null;
}

/** The guide line of a snap, with the gap label when the two items sit side by side. */
export function guideFor(axis: Axis, match: Match, moving: SnapItem) {
  const other: Axis = axis === 'x'
    ? 'y'
    : 'x';
  const own = spanOf(moving, other);
  const theirs = spanOf(match.target, other);
  const gap = contentGap(spanOf(moving, axis), spanOf(match.target, axis));

  return {
    axis,
    position: match.position,
    from: Math.min(own.start, theirs.start),
    to: Math.max(own.end, theirs.end),
    gap,
    gapAt: (Math.max(own.start, theirs.start) + Math.min(own.end, theirs.end)) / 2,
  } as const satisfies Guide;
}

function shifted(item: SnapItem, dx: number, dy: number) {
  return { box: {
    ...item.box,
    x: item.box.x + dx,
    y: item.box.y + dy,
  }, padding: item.padding } as const satisfies SnapItem;
}

/**
 * Snaps a moved item to every edge, center and padded content edge of every target (the canvas is one of them).
 * `dx`/`dy` is the raw move; the answer is the move after snapping, and the guides to draw.
 */
export function snapMove(
  item: SnapItem,
  dx: number,
  dy: number,
  targets: readonly SnapItem[],
  threshold: number,
) {
  const moved = shifted(item, dx, dy);
  const ownX: number[] = linesOf(spanOf(moved, 'x'));
  const ownY: number[] = linesOf(spanOf(moved, 'y'));
  const onX: Match | null = closestLine(ownX, targets, 'x', threshold);
  const onY: Match | null = closestLine(ownY, targets, 'y', threshold);
  const finalDx: number = Math.round(dx + (onX?.delta ?? 0));
  const finalDy: number = Math.round(dy + (onY?.delta ?? 0));
  const placed = shifted(item, finalDx, finalDy);
  const guides: Guide[] = [];

  if (onX) {
    guides.push(guideFor('x', onX, placed));
  }

  if (onY) {
    guides.push(guideFor('y', onY, placed));
  }

  return {
    dx: finalDx,
    dy: finalDy,
    guides,
  } as const satisfies SnapResult;
}

/** The outer box around several boxes. */
export function unionBox(boxes: readonly Box[]) {
  const left = Math.min(...boxes.map((box) => box.x));
  const top = Math.min(...boxes.map((box) => box.y));
  const right = Math.max(...boxes.map((box) => box.x + box.width));
  const bottom = Math.max(...boxes.map((box) => box.y + box.height));

  return {
    x: left,
    y: top,
    width: right - left,
    height: bottom - top,
  } as const satisfies Box;
}
