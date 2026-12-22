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

import { computed, toValue, type ComputedRef, type MaybeRefOrGetter } from 'vue';

import { useChannelAccess, type ChannelAccess } from '@/api/access';

import { useCurrentChannel } from './useCurrentChannel';

// The way to gate an element (a tab, panel or button): `const { can } = useCan()`, then
// `v-if="can('commands:write')"`. Page access is gated by meta.action on the route instead.
// Until the bot has answered, `can` is false for every key, so nothing shows that cannot be used.
export function useCan(): ChannelAccess {
  const { channelId } = useCurrentChannel();

  return useChannelAccess(channelId);
}

// The current channel id, or null while the user may not do `actionKey` there. A channel query given
// this id stays off for a moderator, so a read the role may not make never shows a load error.
export function useChannelIdWhen(actionKey: string): ComputedRef<string | null> {
  const { channelId } = useCurrentChannel();

  return channelIdWhen(useChannelAccess(channelId), channelId, actionKey);
}

// The same for a given channel and its access: the id while `actionKey` is held there, else null.
export function channelIdWhen(
  access: ChannelAccess,
  channelId: MaybeRefOrGetter<string | null>,
  actionKey: string,
): ComputedRef<string | null> {
  return computed(() =>
    access.can(actionKey)
      ? toValue(channelId)
      : null);
}
