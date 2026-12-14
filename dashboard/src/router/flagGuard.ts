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

import type { RouteLocationNormalized, RouteLocationRaw } from 'vue-router';

import { clientFlagsOptions, isOn, type ClientFlagKey } from '@/api/clientFlags';
import { ensureQuery } from '@/api/queryClient';

import { targetChannelId } from './accessGuard';

// The page one level up in the address: /app/overlays/visual-editor goes to /app/overlays.
function parentPath(to: RouteLocationNormalized) {
  return {
    path: to.path.replace(/\/[^/]+\/?$/, ''),
    replace: true,
  } as const satisfies RouteLocationRaw;
}

async function flagOn(to: RouteLocationNormalized, key: ClientFlagKey): Promise<boolean> {
  const channelId = await targetChannelId(to);

  if (channelId === null)
    return false;

  const flags = await ensureQuery(clientFlagsOptions(channelId));

  return isOn(flags, key);
}

// A page behind a flag opens only while the flag is on in the target channel. Off, unknown or unreadable all
// count as off, because the flag hides work that is not ready.
export async function flagGuard(to: RouteLocationNormalized): Promise<true | RouteLocationRaw> {
  const key = to.meta.flag;

  if (key === undefined)
    return true;

  const open = await flagOn(to, key).catch(() => false);

  return open
    ? true
    : parentPath(to);
}
