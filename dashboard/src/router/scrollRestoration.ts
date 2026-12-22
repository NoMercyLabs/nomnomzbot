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

import { nextTick, type App } from 'vue';
import type { Router } from 'vue-router';
import {
  SCROLL_RESTORATION_CAPTURE_DEFAULT,
  SCROLL_RESTORATION_RESTORE_DEFAULT,
  ScrollRestoration,
  useScrollRestoration,
} from 'vue-router/experimental';

// Where the window stands after a navigation: back and forward return to where the reader was, a link to a section
// (`/#deploy`) lands on that section, and a link to a page opens it at its top.
// The router keeps the last place of every path and would use it on every visit, so a link to a page the reader had
// left at its end opened that page at its end (Stoney, 2026-12-22: "I'm at the end of the page instead of the top of
// the page. Very bad."). A kept place counts only for back and forward, which the router's history announces, and
// for a reload.
// Call it before `app.use(router)`: the router's plugin must be installed first. The root component switches it on
// with `useWindowScroll()`.
export function installScrollRestoration(app: App, router: Router): void {
  let wentBack = performance
    .getEntriesByType('navigation')
    .some((entry) => 'type' in entry && entry.type !== 'navigate');

  router.options.history.listen(() => {
    wentBack = true;
  });

  app.use(ScrollRestoration, {
    router,
    capture: SCROLL_RESTORATION_CAPTURE_DEFAULT,
    // The root component hears of a navigation before the new page is drawn, and the place to return to can lie
    // below the end of the old page, so the window moves once the new page stands.
    restore: (entry, to) => {
      const kept = wentBack
        ? entry
        : undefined;

      wentBack = false;
      void nextTick(() => SCROLL_RESTORATION_RESTORE_DEFAULT(kept, to));
    },
  });
}

// For the root component of an app that called `installScrollRestoration`: without it no navigation moves the window.
export const useWindowScroll = useScrollRestoration;
