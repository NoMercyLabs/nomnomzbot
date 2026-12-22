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

import { watch } from 'vue';
import type { Router } from 'vue-router';

import { i18n } from '@/i18n';

const homeTitle = 'site.home.title';
// The public pages with a title of their own, by route name.
const pageTitles = {
  home: homeTitle,
  features: 'site.features.pageTitle',
} as const satisfies Record<string, string>;

function titleOf(router: Router): string | undefined {
  return (pageTitles as Record<string, string | undefined>)[String(router.currentRoute.value.name)];
}

// A page's words load with the page, after the first paint, so the title is set once they are there:
// after each navigation and after each language change. Until then the title in the HTML (English) stays.
function setTitle(key: string): void {
  if (!i18n.global.te(key)) return;

  document.title = i18n.global.t(key);
}

// The public site: a page without a title of its own carries the homepage's.
export function followSiteTitle(router: Router): void {
  const apply = (): void => setTitle(titleOf(router) ?? homeTitle);

  router.afterEach(apply);
  watch(i18n.global.locale, apply);
}

// The app shares one HTML page, whose title is the homepage's: a page without a title of its own is plain
// "NomNomzBot".
export function followAppTitle(router: Router): void {
  const apply = (): void => {
    const key = titleOf(router);

    if (key) {
      setTitle(key);
    } else {
      document.title = 'NomNomzBot';
    }
  };

  router.afterEach(apply);
  watch(i18n.global.locale, apply);
}
