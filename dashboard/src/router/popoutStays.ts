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

import type { RouteLocationNormalized, Router } from 'vue-router';

function poppedOut(location: RouteLocationNormalized): boolean {
  return location.matched.some((record) => record.meta.popout === true);
}

// A popped-out page is a dock (OBS) or a window of its own, with no menu and no way back. A link out of it
// opens in a new window and the dock keeps its page. Stoney 2026-12-22: "a docked chat should be a dedicated
// dock version"; "we can utilize popup windows if need be".
// It runs first: a guard after it may send the person on (to sign in), and that stays in the window.
export function popoutStays(router: Router) {
  return (to: RouteLocationNormalized, from: RouteLocationNormalized): boolean => {
    const leaves = poppedOut(from) && !poppedOut(to) && to.redirectedFrom === undefined;

    if (!leaves)
      return true;

    window.open(router.resolve(to.fullPath).href, '_blank', 'popup,width=1100,height=800');

    return false;
  };
}
