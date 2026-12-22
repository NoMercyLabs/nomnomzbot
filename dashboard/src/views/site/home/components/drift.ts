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

// The path one floating widget wanders (brand.css .brand-bob): reach, sway, pace and starting point all differ per
// widget, so no two float together (Stoney, 2026-12-09: "make these float separately too").
const reach = [7, -11, 9, -5, 12, -8];
const lift = [10, 6, 14, 8, 12, 5];
const sway = [1.5, -2, 1, -1.2, 2.2, -0.8];
const pace = [6.3, 7.9, 5.4, 8.7, 6.9, 9.4];

export function driftOf(index: number): Record<string, string> {
  const at = index % reach.length;

  return {
    '--drift-x': `${reach[at]}px`,
    '--drift-y': `${lift[at]}px`,
    '--drift-r': `${sway[at]}deg`,
    animationDuration: `${pace[at]}s`,
    animationDelay: `${-index * 1.7}s`,
  };
}
