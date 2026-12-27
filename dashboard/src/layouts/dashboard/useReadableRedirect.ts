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
import { useRoute, useRouter } from 'vue-router';

import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { routeChannel } from '@/router/channelRoutes';

import { navByMode } from './navModes';
import { useNavigation } from './useNavigation';

// A page whose read action the person does not hold shows failing panels. The person lands on the first
// page the sidebar offers instead, so a previewed role never meets a page it cannot read.
export function useReadableRedirect(): void {
  const router = useRouter();
  const route = useRoute();
  const navigation = useNavigation();
  const { current } = useCurrentChannel();

  // True between a channel pick and its page: the address still names the old channel while the sidebar
  // already reads the new one. A redirect then would fight the switch.
  function isSwitching(): boolean {
    const named = routeChannel(route);

    if (named === null)
      return false;

    const login = current.value?.login;

    return login !== undefined && named.toLowerCase() !== login.toLowerCase();
  }

  watch(
    () => [
      route.name,
      navigation.entries.value.map((entry) => entry.route),
      isSwitching(),
    ] as const,
    ([name, readableRoutes, switching]) => {
      if (switching) return;

      const mode = route.meta.navMode ?? 'dashboard';
      const owner = navByMode[mode]
        .flatMap((group) => group.entries)
        .find((entry) => navigation.isCurrent(entry));
      const first = readableRoutes[0];

      if (typeof name !== 'string' || owner === undefined || first === undefined) return;

      if (!readableRoutes.includes(owner.route)) {
        void router.replace({ name: first });
      }
    },
    { immediate: true },
  );
}
