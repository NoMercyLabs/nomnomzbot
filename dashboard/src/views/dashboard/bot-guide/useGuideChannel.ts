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

import { computed, type ComputedRef } from 'vue';
import { useRoute } from 'vue-router';

import { useCurrentChannel, type ChannelChoice } from '@/composables/useCurrentChannel';
import { useKickChannel } from '@/composables/useKickChannel';

export type GuideChannel = {
  platform: ComputedRef<'twitch' | 'kick'>;
  channel: ComputedRef<ChannelChoice | null>;
  channelId: ComputedRef<string | null>;
};

// The channel the guide picks a voice for: the Kick channel when it is open, or when the address asks for it.
export function useGuideChannel() {
  const route = useRoute();
  const { current, channelId: openId } = useCurrentChannel();
  const kick = useKickChannel();

  const kickTarget = computed(() =>
    current.value?.provider === 'kick' || route.query.on === 'kick'
      ? kick.value
      : null);

  return {
    platform: computed(() =>
      kickTarget.value
        ? 'kick'
        : 'twitch'),
    channel: computed(() => kickTarget.value ?? current.value),
    channelId: computed(() => kickTarget.value?.channelId ?? openId.value),
  } as const satisfies GuideChannel;
}
