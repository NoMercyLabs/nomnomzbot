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

import { computed, ref, toValue, type MaybeRefOrGetter } from 'vue';
import { useI18n } from 'vue-i18n';

import { useChannelAccess } from '@/api/access';
import { useStartLockdown } from '@/api/lockdown';
import { errorText } from '@/lib/errors';

// The lockdown the mod tools start runs on Twitch; the panic button starts the same one.
const platform = 'twitch';

// The chat header's panic button: one press starts the bot's lockdown, with no confirm step.
// It shows only to a person who may start a lockdown, and only while no alarm is on: the alarm bar then
// carries the way back. The viewer chat passes no channel, so it never shows.
export function useChatPanic(
  channelId: MaybeRefOrGetter<string | null>,
  alarmOn: MaybeRefOrGetter<boolean>,
) {
  const { t } = useI18n();
  const access = useChannelAccess(channelId);
  const start = useStartLockdown(channelId);
  const failure = ref<string | null>(null);

  const shown = computed(() =>
    toValue(channelId) !== null && access.can('spam:lockdown:manage') && !toValue(alarmOn));

  async function panic(): Promise<void> {
    failure.value = null;

    try {
      await start.mutateAsync(platform);
    } catch (error) {
      failure.value = errorText(error, t);
    }
  }

  return {
    shown,
    panicking: start.isPending,
    failure,
    panic,
  };
}
