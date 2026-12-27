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

import { merge } from '@/lib/array';

import type { NavEntry } from './navigation';

export type NavSplit = {
  bar: NavEntry[];
  sheet: NavEntry[];
};

// All five slots of the phone bar hold pages when the pages fit, otherwise four pages and More.
const bottomSlots = 5;
// Six names fit the rail of a phone held sideways, 360 px high.
const railSlots = 6;

// Pages fill the slots while there is room; the kept pages win them once More is needed.
function split(entries: NavEntry[], slots: number, keeps: (entry: NavEntry) => boolean): NavSplit {
  if (entries.length <= slots)
    return { bar: entries, sheet: [] };

  const ranked = merge(
    entries.filter(keeps),
    entries.filter((entry) => !keeps(entry)),
  );
  const bar = ranked.slice(0, slots - 1);

  return { bar, sheet: entries.filter((entry) => !bar.includes(entry)) };
}

export function splitBottomBar(entries: NavEntry[]): NavSplit {
  return split(entries, bottomSlots, (entry) =>
    entry.bottom === true);
}

export function splitRail(entries: NavEntry[]): NavSplit {
  return split(entries, railSlots, (entry) =>
    entry.bottom === true || entry.rail === true);
}
