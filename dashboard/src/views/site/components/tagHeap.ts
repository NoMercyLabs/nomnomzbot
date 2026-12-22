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

// How the tags of a pile lie: every tag leans and sits a little off the line, so a pile never reads as a row
// (Stoney, 2026-12-22: "where's the playfulness?").

// Each tag's lean and drop, in degrees and px.
const PILE = [[-4, 0], [3, 7], [-2, -3], [5, 8], [-3, -2], [2, 6]] as const;

export function tagHeap(index: number) {
  const [lean, drop] = PILE[index % PILE.length] ?? [0, 0];

  return { rotate: `${lean}deg`, translate: `0 ${drop}px` };
}
