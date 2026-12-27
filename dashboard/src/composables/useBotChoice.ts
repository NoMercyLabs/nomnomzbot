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
import { computed, toValue, type ComputedRef, type MaybeRefOrGetter } from 'vue';

import { useBotSetup } from '@/api/whiteLabelBot';

import { useCan } from './useCan';
import { useCurrentChannel, type ChannelChoice } from './useCurrentChannel';

// The channels whose guide was closed with "Later". It lasts for this visit only, so the guide comes back next time.
export const postponedGuides = useSessionStorage<string[]>('nnz.botGuide.later', []);

export type BotChoice = {
  // The streamer has not picked who speaks yet, and this person is the one who may pick.
  needsChoice: ComputedRef<boolean>;
  hasChoice: ComputedRef<boolean>;
  postponed: ComputedRef<boolean>;
  postpone: () => void;
};

// Whether the "who speaks in chat" guide is still open for a channel: only its owner picks. Without a target it
// asks about the open channel.
export function useBotChoice(target?: MaybeRefOrGetter<ChannelChoice | null>) {
  const { channelId, current } = useCurrentChannel();
  const { can } = useCan();
  const asked = computed(() =>
    target === undefined
      ? current.value
      : toValue(target));
  const askedId = computed<string | null>(() =>
    target === undefined
      ? channelId.value
      : asked.value?.channelId ?? null);
  const pickerId = computed<string | null>(() =>
    asked.value?.kind === 'own' && can('channelbot:connect')
      ? askedId.value
      : null);
  const setup = useBotSetup(pickerId);

  const needsChoice = computed<boolean>(() => {
    const known = setup.data.value;

    // A Kick channel asks also without a Kick sign-in: the guide then asks to connect it first.
    if (pickerId.value === null || !known || (asked.value?.provider !== 'kick' && !known.ownAccount))
      return false;

    return known.choice === null || known.choice === undefined;
  });

  function postpone(): void {
    const id = askedId.value;

    if (id === null || postponedGuides.value.includes(id)) return;

    postponedGuides.value = postponedGuides.value.concat(id);
  }

  return {
    needsChoice,
    hasChoice: computed(() => Boolean(setup.data.value?.choice)),
    postponed: computed(() => postponedGuides.value.includes(askedId.value ?? '')),
    postpone,
  } as const satisfies BotChoice;
}
