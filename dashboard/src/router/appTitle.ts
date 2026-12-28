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

import type { RouteLocationNormalizedLoaded, Router } from 'vue-router';

import { navByMode } from '@/layouts/dashboard/navModes';
import { merge } from '@/lib/array';
import { viewerNavEntries } from '@/views/viewer/nav/viewerNavigation';

import { pageName } from './channelRoutes';
import { followTitle, publicTitles, type PageTitle } from './siteTitle';

// Pages with no menu entry of their own, or whose menu word another page already uses.
const ownKeys: ReadonlyMap<string, string> = new Map([
  ['dashboard-pipeline', 'frame.pageTitle.pipeline'],
  ['dashboard-bot-guide', 'frame.pageTitle.botGuide'],
  ['dashboard-catalog', 'frame.pageTitle.catalog'],
  ['dashboard-admin-channels-console', 'frame.pageTitle.channelConsole'],
  ['popout-chat', 'frame.nav.chat'],
  ['viewer-channels', 'viewer.channels.title'],
  ['viewer-external-chat', 'frame.pageTitle.externalChat'],
]);

// The menu's own word per route. A "back" entry and one that opens another sidebar name the way, not the page.
function menuKeys(): ReadonlyMap<string, string> {
  const entries = Object.values(navByMode)
    .flatMap((groups) => groups.flatMap((group) => group.entries))
    .filter((entry) => !entry.back && !entry.opens);

  return new Map(
    merge(entries, viewerNavEntries).map((entry) => [entry.route, `frame.nav.${entry.label}`]),
  );
}

function sectionOf(name: string, route: RouteLocationNormalizedLoaded): PageTitle['section'] {
  if (name.startsWith('dashboard-admin'))
    return 'admin';

  if (route.matched[0]?.path === '/me')
    return 'viewer';

  if (route.matched[0]?.path === '/popout')
    return 'popout';

  return undefined;
}

export function followAppTitle(router: Router): void {
  let keys: ReadonlyMap<string, string> | undefined;

  followTitle(router, (route) => {
    // The channel twin of a page (/app/u/<name>/...) carries the same title as the page.
    const name = pageName(String(route.name));
    const publicTitle = publicTitles.get(name);

    if (publicTitle)
      return publicTitle;

    keys ??= menuKeys();
    const key = ownKeys.get(name) ?? route.meta.titleKey ?? keys.get(name);

    return key
      ? { key, section: sectionOf(name, route) }
      : undefined;
  });
}
