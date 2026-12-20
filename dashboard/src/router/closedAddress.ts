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

import { ref } from 'vue';
import type { RouteLocationNormalized, RouteLocationRaw } from 'vue-router';

import { channelAccessOptions } from '@/api/access';
import { ensureQuery } from '@/api/queryClient';

import { targetChannelId } from './accessGuard';

export type ClosedReason = 'hosted' | 'viewerChat';

// Why the last address the person asked for was not opened. The frame shows it, then clears it.
export const closedReason = ref<ClosedReason | null>(null);

const viewerChatName = /^(u:)?dashboard-viewer-chat$/;

// The viewer chat is the chat for people without the full one. Someone who holds both gets the full chat, and a notice.
// A channel or access that cannot be read keeps the page, like the access guard.
export async function viewerChatGuard(
  to: RouteLocationNormalized,
): Promise<true | RouteLocationRaw> {
  const name = typeof to.name === 'string'
    ? to.name
    : '';

  if (!viewerChatName.test(name))
    return true;

  try {
    const channelId = await targetChannelId(to);

    if (channelId === null)
      return true;

    const access = await ensureQuery(channelAccessOptions(channelId));

    if (!access.heldActionKeys.includes('chat:read'))
      return true;

    closedReason.value = 'viewerChat';

    return {
      name: name.replace('viewer-chat', 'chat'),
      params: to.params,
      query: to.query,
      replace: true,
    };
  } catch {
    return true;
  }
}
