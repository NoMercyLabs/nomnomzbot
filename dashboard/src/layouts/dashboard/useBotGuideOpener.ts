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

import { computed, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';

import { viewAs } from '@/api/viewAs';
import { useActAsExit } from '@/composables/useActAs';
import { useBotChoice } from '@/composables/useBotChoice';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { pageName } from '@/router/channelRoutes';

// A new streamer lands on home and nothing speaks in chat yet, so home gives way to the guide that asks who does.
// Only the dashboard frame calls this: a dock or popout has its own frame and never opens the guide.
export function useBotGuideOpener(): void {
  const router = useRouter();
  const route = useRoute();
  const { current, isLoaded } = useCurrentChannel();
  const { needsChoice, postponed } = useBotChoice();
  const { acting } = useActAsExit();

  // Never in the middle of a stream, and never for somebody who looks through another role or person.
  const isCalm = computed<boolean>(() =>
    isLoaded.value &&
    current.value?.isLive === false &&
    current.value.suspension === null &&
    !acting.value &&
    viewAs.value === '');
  const opens = computed<boolean>(() =>
    pageName(String(route.name ?? '')) === 'dashboard-home' &&
    isCalm.value &&
    needsChoice.value &&
    !postponed.value);

  watch(
    opens,
    (now) => {
      if (now) {
        void router.replace({ name: 'dashboard-bot-guide' });
      }
    },
    { immediate: true },
  );
}
