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

import { useCurrentChannel, type ChannelChoice } from './useCurrentChannel';

// The Kick channel a person means: the open one, or their own beside their own open channel. A moderated channel
// never leads to the person's own Kick channel.
export function useKickChannel(): ComputedRef<ChannelChoice | null> {
  const { current, channels } = useCurrentChannel();

  return computed(() => {
    const open = current.value;

    if (open?.provider === 'kick')
      return open;

    if (open?.kind !== 'own')
      return null;

    return channels.value.find(
      (row) => row.kind === 'own' && row.provider === 'kick' && row.channelId !== null,
    ) ?? null;
  });
}
