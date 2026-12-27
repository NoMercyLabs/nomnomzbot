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

import { computed } from 'vue';
import { useRoute } from 'vue-router';

import { useChannelAccess } from '@/api/access';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { routeChannel } from '@/router/channelRoutes';

// True between a channel pick and its page: the address names one channel while the access is still
// read for the other, so nothing can be said about the page yet.
export function useChannelSwitching() {
  const route = useRoute();
  const { current } = useCurrentChannel();

  return computed<boolean>(() => {
    const named = routeChannel(route);
    const login = current.value?.login;

    return named !== null && login !== undefined && named.toLowerCase() !== login.toLowerCase();
  });
}

// The open page names an action key the person does not hold in this channel.
export function usePageRefused() {
  const route = useRoute();
  const { channelId } = useCurrentChannel();
  const access = useChannelAccess(channelId);
  const isSwitching = useChannelSwitching();

  return computed<boolean>(() => {
    const needed = route.meta.action;

    if (needed === undefined || isSwitching.value)
      return false;

    return access.known.value && !access.can(needed);
  });
}
