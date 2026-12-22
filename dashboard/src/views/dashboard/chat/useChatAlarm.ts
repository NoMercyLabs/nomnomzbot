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

import { computed, type MaybeRefOrGetter } from 'vue';

import { useChannelAccess } from '@/api/access';
import { openWindows, useEndLockdown, useLockdown } from '@/api/lockdown';
import { useSetShieldMode, useShieldMode } from '@/api/shield';
import { channelIdWhen } from '@/composables/useCan';
import type { PanelState } from '@/composables/usePanelState';
import { useHubCache } from '@/realtime/hubCache';
import { shieldStartKey, type ShieldStart } from '@/realtime/shieldStart';

export type AlarmKind = 'shield' | 'lockdown' | 'both';

function alarmKind(shieldOn: boolean, lockdownOn: boolean): AlarmKind | null {
  if (shieldOn && lockdownOn)
    return 'both';

  if (shieldOn)
    return 'shield';

  return lockdownOn
    ? 'lockdown'
    : null;
}

function earliest(moments: readonly (string | undefined)[]): string | null {
  const known = moments.filter((moment): moment is string =>
    moment !== undefined);

  // `filter` made a new list, so sorting it in place touches nothing else.
  return known.sort()[0] ?? null;
}

// Shield mode and the bot's lockdown of the open channel: the chat alarm, read only by a person who may read it.
// The viewer chat passes no channel, so it never reads either state.
export function useChatAlarm(channelId: MaybeRefOrGetter<string | null>) {
  const access = useChannelAccess(channelId);
  const shieldId = channelIdWhen(access, channelId, 'moderation:shieldmode:read');
  const lockdownId = channelIdWhen(access, channelId, 'spam:lockdown:read');
  const shield = useShieldMode(shieldId);
  const shieldStart = useHubCache<ShieldStart>(shieldStartKey, shieldId);
  const lockdown = useLockdown(lockdownId);
  const setShield = useSetShieldMode(channelId);
  const endLockdown = useEndLockdown(channelId);

  const shieldOn = computed(() =>
    shield.data.value === true);
  const windows = computed(() =>
    openWindows(lockdown.data.value));
  const lockdownOn = computed(() =>
    windows.value.length > 0);
  const kind = computed(() =>
    alarmKind(shieldOn.value, lockdownOn.value));

  const shieldSince = computed(() =>
    shieldOn.value
      ? shieldStart.data.value?.startedAt
      : undefined);
  const since = computed(() =>
    earliest([shieldSince.value, windows.value[0]?.startedAt]));
  // Only the hub names the moderator, and only for shield mode; a lockdown is the bot's own.
  const by = computed(() =>
    kind.value === 'shield'
      ? shieldStart.data.value?.moderatorName ?? null
      : null);

  const settled = computed(() =>
    !shield.isLoading.value && !lockdown.isLoading.value);

  // The chat waits for both states, so it never shows calm before it turns red. The bar lives in the
  // ready body, so an empty chat stays ready while the alarm is on.
  function feedState(state: PanelState): PanelState {
    if (!settled.value)
      return 'loading';

    return kind.value !== null && state === 'empty'
      ? 'ready'
      : state;
  }

  const mayEndShield = computed(() =>
    shieldOn.value && access.can('moderation:shieldmode:write'));
  const mayEndLockdown = computed(() =>
    lockdownOn.value && access.can('spam:lockdown:manage'));

  // A failed call shows through the app's mutation error toast.
  function turnOff(): void {
    if (mayEndShield.value) {
      setShield.mutate(false);
    }

    if (!mayEndLockdown.value) return;

    for (const window of windows.value) {
      endLockdown.mutate(window.platform);
    }
  }

  return {
    kind,
    since,
    by,
    feedState,
    canTurnOff: computed(() =>
      mayEndShield.value || mayEndLockdown.value),
    turningOff: computed(() =>
      setShield.isPending.value || endLockdown.isPending.value),
    turnOff,
  };
}
