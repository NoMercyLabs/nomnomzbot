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
import type { RouteLocationNormalizedLoaded, Router } from 'vue-router';

import { i18n } from '@/i18n';

export type PageTitle = {
  // Words key of the page's name.
  key: string;
  // The part of the app, added where two parts have a page with the same name.
  section?: 'admin' | 'viewer' | 'popout';
  // The words already hold the product name, so they are the whole title.
  whole?: true;
};

const homeTitle = { key: 'site.home.title', whole: true } as const satisfies PageTitle;

// The public pages, by route name. A Map, so a route name never reads a property of Object.
export const publicTitles: ReadonlyMap<string, PageTitle> = new Map<string, PageTitle>([
  ['home', homeTitle],
  ['features', { key: 'site.features.pageTitle', whole: true }],
  ['login', { key: 'frame.pageTitle.signIn' }],
  ['welcome', { key: 'site.welcome.title' }],
  ['invite', { key: 'site.invite.title' }],
  ['setup', { key: 'frame.pageTitle.setup' }],
  ['legal-privacy', { key: 'site.legal.privacy.title' }],
  ['legal-terms', { key: 'site.legal.terms.title' }],
  ['forbidden', { key: 'site.forbidden.title' }],
  ['not-found', { key: 'site.notFound.title' }],
]);

// A page's words load with the page, after the first paint, so the title is set once they are there:
// after each navigation and after each language change. Until then the title in the HTML (English) stays.
function setTitle({ key, section, whole }: PageTitle): void {
  const { t, te } = i18n.global;

  if (!te(key)) return;

  if (whole) {
    document.title = t(key);

    return;
  }

  const page = section
    ? t(`frame.pageTitle.${section}`, { page: t(key) })
    : t(key);

  document.title = t('frame.pageTitle.full', { page });
}

// A page that has no title of its own is plain "NomNomzBot".
export function followTitle(
  router: Router,
  titleOf: (route: RouteLocationNormalizedLoaded) => PageTitle | undefined,
): void {
  const apply = (): void => {
    const title = titleOf(router.currentRoute.value);

    if (title) {
      setTitle(title);
    } else {
      document.title = 'NomNomzBot';
    }
  };

  router.afterEach(apply);
  watch(i18n.global.locale, apply);
}

// The public site: a page without a title of its own carries the homepage's.
export function followSiteTitle(router: Router): void {
  followTitle(router, (route) =>
    publicTitles.get(String(route.name)) ?? homeTitle);
}
