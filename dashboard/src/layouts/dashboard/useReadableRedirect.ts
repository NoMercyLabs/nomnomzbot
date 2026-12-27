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

import { navByMode } from './navModes';
import { useNavigation } from './useNavigation';
import { useChannelSwitching } from './usePageRefused';

// A person who loses a page while it is open (a previewed role, a changed permission) goes to the first page the
// sidebar offers. A page that was never theirs stays at its address: the frame explains it there (PageNoAccess).
export function useReadableRedirect(): void {
  const router = useRouter();
  const route = useRoute();
  const navigation = useNavigation();
  // A redirect during a channel switch would fight the switch.
  const isSwitching = useChannelSwitching();
  // The open page, once the person was seen to hold it.
  let heldPage: string | null = null;

  watch(
    () => [
      route.name,
      navigation.entries.value.map((entry) => entry.route),
      isSwitching.value,
    ] as const,
    ([name, readableRoutes, switching]) => {
      if (switching) return;

      const mode = route.meta.navMode ?? 'dashboard';
      const owner = navByMode[mode]
        .flatMap((group) => group.entries)
        .find((entry) => navigation.isCurrent(entry));
      const first = readableRoutes[0];

      if (typeof name !== 'string' || owner === undefined || first === undefined) return;

      if (readableRoutes.includes(owner.route)) {
        heldPage = name;
      } else if (heldPage === name) {
        void router.replace({ name: first });
      }
    },
    { immediate: true },
  );
}
