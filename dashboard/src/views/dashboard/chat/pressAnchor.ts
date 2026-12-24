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

import { clamp } from '@vueuse/core';

// Where a menu opens for a finger: a spot to float beside, and the side of it with the most room.
export interface PressAnchor {
  side: 'top' | 'bottom';
  reference: { getBoundingClientRect: () => DOMRect };
}

// The menu keeps clear of the finger, and of the pressed row as long as that row ends near the finger.
const FINGER = 28;
const REACH = 56;

// Stoney 2026-12-24: "forced above is also very bad, it should be aware of its own position".
export function pressAnchor(
  row: Pick<DOMRect, 'top' | 'bottom'>,
  press: Pick<MouseEvent, 'clientX' | 'clientY'>,
) {
  const { clientX, clientY } = press;
  const above = clamp(clientY - row.top, FINGER, REACH);
  const below = clamp(row.bottom - clientY, FINGER, REACH);
  const spot = new DOMRect(clientX, clientY - above, 0, above + below);

  return {
    side: clientY > window.innerHeight / 2
      ? 'top'
      : 'bottom',
    reference: { getBoundingClientRect: () => spot },
  } as const satisfies PressAnchor;
}
