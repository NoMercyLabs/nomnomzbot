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

import { useSessionStorage } from '@vueuse/core';
import { computed, type ComputedRef } from 'vue';

import { useBotSetup } from '@/api/whiteLabelBot';

import { useCan } from './useCan';
import { useCurrentChannel } from './useCurrentChannel';

// The channels whose guide was closed with "Later". It lasts for this visit only, so the guide comes back next time.
export const postponedGuides = useSessionStorage<string[]>('nnz.botGuide.later', []);

export type BotChoice = {
  // The streamer has not picked who speaks yet, and this person is the one who may pick.
  needsChoice: ComputedRef<boolean>;
  postponed: ComputedRef<boolean>;
  postpone: () => void;
};

// Whether the "who speaks in chat" guide is still open for this channel: only the owner of a Twitch channel picks.
export function useBotChoice() {
  const { channelId, current } = useCurrentChannel();
  const { can } = useCan();
  const pickerId = computed<string | null>(() =>
    current.value?.kind === 'own' && can('channelbot:connect')
      ? channelId.value
      : null);
  const setup = useBotSetup(pickerId);

  const needsChoice = computed<boolean>(() => {
    const known = setup.data.value;

    if (pickerId.value === null || !known?.ownAccount)
      return false;

    return known.choice === null || known.choice === undefined;
  });

  function postpone(): void {
    const id = channelId.value;

    if (id === null || postponedGuides.value.includes(id)) return;

    postponedGuides.value = postponedGuides.value.concat(id);
  }

  return {
    needsChoice,
    postponed: computed(() => postponedGuides.value.includes(channelId.value ?? '')),
    postpone,
  } as const satisfies BotChoice;
}
