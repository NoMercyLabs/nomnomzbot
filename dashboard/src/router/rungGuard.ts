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

import type { NavigationGuard, RouteLocationRaw } from 'vue-router';

import { channelAccessOptions } from '@/api/access';
import {
  channelDirectoryOptions,
  moderatedChannelsQuery,
  myChannelsQuery,
} from '@/api/channels';
import { ensureQuery } from '@/api/queryClient';
import { channelChoices, type ChannelChoice } from '@/composables/useCurrentChannel';
import { heldManagementPage } from '@/layouts/dashboard/heldManagementPage';

import { channelParam } from './channelRoutes';

type Named = { channelId: string; onBot: boolean };

async function managedChoice(login: string): Promise<ChannelChoice | undefined> {
  const [mine, moderated] = await Promise.all([
    ensureQuery(myChannelsQuery),
    ensureQuery(moderatedChannelsQuery),
  ]);

  return channelChoices(mine, moderated).find((row) => row.login.toLowerCase() === login);
}

// Any channel by its login: the person's own and moderated lists first, then the public directory.
// A moderated channel not entered yet stays on the operator page, which enters it (useRouteChannel).
async function resolveChannel(login: string): Promise<Named | null> {
  const managed = await managedChoice(login);

  if (managed !== undefined) {
    return managed.channelId === null
      ? null
      : { channelId: managed.channelId, onBot: true };
  }

  const rows = await ensureQuery(channelDirectoryOptions(login));
  const found = rows.find((row) => row.login.toLowerCase() === login);

  return found === undefined
    ? null
    : { channelId: found.id, onBot: found.onBot };
}

function viewerShell(login: string, named: Named): RouteLocationRaw {
  return named.onBot
    ? {
        name: 'viewer-me',
        params: { channel: login },
        replace: true,
      }
    : {
        name: 'viewer-external-chat',
        params: { channel: login },
        query: { id: named.channelId },
        replace: true,
      };
}

// The shell is chosen per channel from the held action keys: one or more management pages held keeps the
// operator shell (/app/u/x); none sends the person to the viewer shell (/me/x), and a channel the bot
// does not serve goes to its chat (/me/x/twitch). A channel that cannot be found or read is left alone,
// so a missing channel still gets the no-access screen and the server still refuses every call.
export function rungGuard(): NavigationGuard {
  return async (to) => {
    const raw = to.params[channelParam];

    if (typeof raw !== 'string')
      return true;

    const login = raw.toLowerCase();

    try {
      const named = await resolveChannel(login);

      if (named === null)
        return true;

      if (!named.onBot)
        return viewerShell(raw, named);

      const access = await ensureQuery(channelAccessOptions(named.channelId));

      return heldManagementPage(new Set<string>(access.heldActionKeys))
        ? true
        : viewerShell(raw, named);
    } catch {
      return true;
    }
  };
}
