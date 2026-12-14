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

// Which named boxes show their label. Boxes stack (a streamer's sources often share one spot or the whole canvas),
// and labels drawn on top of each other read as nothing, so no two shown labels ever overlap.
import { merge } from '@/lib/array';

import type { Box } from '@/lib/canvas/snap';

/** A named box on the canvas and the lines its label draws, in canvas pixels. */
export type LabelBox = {
  id: string;
  box: Box;
  // Degrees clockwise around the box's top-left corner, as the canvas turns it.
  rotation: number;
  lines: readonly LabelLine[];
};

export type LabelLine = {
  text: string;
  // The line's font size in canvas pixels.
  size: number;
};

// A wide glyph's share of the font size, so the estimate never comes out narrower than the drawn text.
const GLYPH_WIDTH: number = 0.62;
const LINE_HEIGHT: number = 1.25;
// The gap between the lines and the box's own inset, as the poster draws them.
const LINE_GAP: number = 8;
const INSET: number = 16;

function lineWidth(line: LabelLine): number {
  return line.text.length * line.size * GLYPH_WIDTH;
}

/**
 * The canvas rect a box's label covers: its lines stacked in the middle of the box, the first line never wider
 * than the box. A turned box (turned around its top-left corner) covers the upright rect around its turned label.
 */
export function labelRect(label: LabelBox) {
  const { box, rotation } = label;
  const [first, ...rest] = label.lines;
  const nameWidth = first
    ? Math.min(lineWidth(first), Math.max(0, box.width - INSET * 2))
    : 0;
  const width = Math.max(nameWidth, ...rest.map(lineWidth));
  const heights = label.lines.map((line) => line.size * LINE_HEIGHT);
  const gaps = LINE_GAP * Math.max(0, heights.length - 1);
  const height = heights.reduce((sum, next) => sum + next, gaps);
  const radians = (rotation * Math.PI) / 180;
  const cos = Math.cos(radians);
  const sin = Math.sin(radians);
  const centerX = box.x + (box.width / 2) * cos - (box.height / 2) * sin;
  const centerY = box.y + (box.width / 2) * sin + (box.height / 2) * cos;
  const coverWidth = Math.abs(width * cos) + Math.abs(height * sin);
  const coverHeight = Math.abs(width * sin) + Math.abs(height * cos);

  return {
    x: centerX - coverWidth / 2,
    y: centerY - coverHeight / 2,
    width: coverWidth,
    height: coverHeight,
  } as const satisfies Box;
}

function overlaps(a: Box, b: Box): boolean {
  const width = Math.min(a.x + a.width, b.x + b.width) - Math.max(a.x, b.x);
  const height = Math.min(a.y + a.height, b.y + b.height) - Math.max(a.y, b.y);

  return width > 0 && height > 0;
}

/**
 * The ids whose label shows. The focused boxes (selected, hovered) go first, then every other box from the top one
 * down; a label shows only when it overlaps no label already shown.
 */
export function shownLabels(
  labels: readonly LabelBox[],
  focused: readonly (string | null)[],
): Set<string> {
  const first = labels.filter((label) => focused.includes(label.id));
  const others = [...labels].reverse().filter((label) => !focused.includes(label.id));
  const placed: Box[] = [];
  const shown = new Set<string>();

  for (const label of merge(first, others)) {
    const rect = labelRect(label);

    if (placed.some((other) => overlaps(rect, other))) continue;

    placed.push(rect);
    shown.add(label.id);
  }

  return shown;
}
