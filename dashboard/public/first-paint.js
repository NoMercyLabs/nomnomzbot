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

// Puts the chosen theme on the page before the browser paints it, so a light page never flashes dark. It is a file
// of its own because the Content-Security-Policy refuses inline scripts, and a plain script because a module runs
// after the first paint. The app takes over in src/composables/useTheme.ts, which stores the choice.
(() => {
  // feature-preview.html reads the theme from its address, never from the choice of the person who looks.
  const fromAddress = document.currentScript?.dataset.theme === 'address';

  function chosen() {
    if (fromAddress)
      return new URLSearchParams(location.search).get('theme');

    try {
      return localStorage.getItem('nnz.theme');
    } catch {
      // Storage is blocked: the page keeps the default.
      return null;
    }
  }

  const choice = chosen();
  const deviceIsLight = window.matchMedia?.('(prefers-color-scheme: light)').matches === true;

  if (choice === 'light' || (choice === 'device' && deviceIsLight)) {
    document.documentElement.classList.add('light');
    document.querySelector('meta[name="theme-color"]')?.setAttribute('content', '#ffffff');
  }
})();
