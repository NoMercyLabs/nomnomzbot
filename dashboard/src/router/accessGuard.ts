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

import type { NavigationGuard, RouteLocationNormalized, RouteLocationRaw, Router } from 'vue-router';

import { channelAccessOptions } from '@/api/access';
import { moderatedChannelsQuery, myChannelsQuery } from '@/api/channels';
import { ensureQuery } from '@/api/queryClient';
import { channelChoices, chosenChannelId, pickCurrent } from '@/composables/useCurrentChannel';
import { landingOrder } from '@/layouts/dashboard/navigation';
import { forbiddenRoute } from '@/views/site/forbidden/route';

import { channelParam } from './channelRoutes';

const variantMark = 'u:';
const viewerChannelParam = 'channel';
const viewerPage = 'viewer-me';
const forbiddenPageName = forbiddenRoute.name;

// The channel login the address names: /app/u/:channelName or a viewer page under /me/:channel.
function namedChannel(to: RouteLocationNormalized): string | undefined {
  const manage = to.params[channelParam];
  const viewer = to.params[viewerChannelParam];

  if (typeof manage === 'string')
    return manage;

  return typeof viewer === 'string'
    ? viewer
    : undefined;
}

// The channel the target page is for: the one named in the address, else the one being managed.
// Null when the channel is not set up in this bot, so no access can be read for it.
export async function targetChannelId(to: RouteLocationNormalized): Promise<string | null> {
  const [mine, moderated] = await Promise.all([
    ensureQuery(myChannelsQuery),
    ensureQuery(moderatedChannelsQuery),
  ]);
  const choices = channelChoices(mine, moderated);
  const named = namedChannel(to);

  if (named === undefined)
    return pickCurrent(choices, chosenChannelId.value)?.channelId ?? null;

  const asked = named.toLowerCase();

  return choices.find((row) => row.login.toLowerCase() === asked)?.channelId ?? null;
}

function opensFor(router: Router, held: ReadonlySet<string>, location: RouteLocationRaw): boolean {
  const target = router.resolve(location);
  const needed = target.meta.action;

  return needed === undefined || held.has(needed);
}

// The first page the person may open, in the channel the refused page was for.
function firstOpenPage(
  router: Router,
  to: RouteLocationNormalized,
  held: ReadonlySet<string>,
) {
  const named = to.params[channelParam];
  const viewing = to.params[viewerChannelParam];

  if (typeof named !== 'string' && typeof viewing === 'string') {
    return {
      name: viewerPage,
      params: { [viewerChannelParam]: viewing },
      replace: true,
    } as const satisfies RouteLocationRaw | true;
  }

  for (const entry of landingOrder()) {
    const name = typeof named === 'string'
      ? `${variantMark}${entry.route}`
      : entry.route;
    const location: RouteLocationRaw = typeof named === 'string'
      ? {
          name,
          params: { [channelParam]: named },
          replace: true,
        }
      : { name, replace: true };
    const allowed = entry.action === undefined || held.has(entry.action);

    if (allowed && router.hasRoute(name) && opensFor(router, held, location))
      return location;
  }

  return true;
}

// The forbidden page: it carries the asked address and the first page the person may open,
// which its one button leads back to.
function forbiddenPage(
  router: Router,
  to: RouteLocationNormalized,
  held: ReadonlySet<string>,
) {
  const open = firstOpenPage(router, to, held);
  const query: Record<string, string> = { from: to.fullPath };

  if (open !== true) {
    query.back = router.resolve(open).fullPath;
  }

  return {
    name: forbiddenPageName,
    query,
    replace: true,
  } as const satisfies RouteLocationRaw;
}

// A page that names meta.action opens only for a person who holds that action key in the target
// channel; anyone else sees the forbidden page, which leads back to the first page they may open.
// A channel or access that cannot be read keeps the page, because the server still refuses every
// call the page makes.
export function accessGuard(router: Router): NavigationGuard {
  return async (to) => {
    const action = to.meta.action;

    if (action === undefined)
      return true;

    try {
      const channelId = await targetChannelId(to);

      if (channelId === null)
        return true;

      const access = await ensureQuery(channelAccessOptions(channelId));
      const held = new Set<string>(access.heldActionKeys);

      if (held.has(action))
        return true;

      return forbiddenPage(router, to, held);
    } catch {
      return true;
    }
  };
}
