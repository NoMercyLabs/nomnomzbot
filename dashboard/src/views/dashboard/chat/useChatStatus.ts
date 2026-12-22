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

import { useQuery } from '@tanstack/vue-query';
import { useIntervalFn, useNow } from '@vueuse/core';
import { computed, ref, toValue, watch, type MaybeRefOrGetter, type Ref } from 'vue';

import { useChannelAccess } from '@/api/access';
import { usePolls, usePredictions } from '@/api/liveOps';
import { useShieldMode } from '@/api/shield';
import { useAdSchedule, useSnoozeAd } from '@/api/stream';
import { adBreakKey, type AdBreak } from '@/realtime/adBreak';
import { useHubStatus } from '@/realtime/hubStatus';

import type { ChatDisplay } from './chatDisplay';
import {
  activeStatus,
  statusActionPermissions,
  type StatusAction,
  type StatusFacts,
  type StatusItem,
} from './statusStrip';

// Only the hub writes the started ad break; this reads it from the cache and never asks the server.
function useAdBreak(channelId: Ref<string | null>) {
  return useQuery<AdBreak | null>({
    queryKey: computed(() =>
      adBreakKey(channelId.value)),
    queryFn: () =>
      null,
    staleTime: Infinity,
    enabled: computed(() =>
      channelId.value !== null),
  });
}

// The hub is "offline" before its first start too, so only a drop after a connection counts as lost.
function useHubDown(): Ref<boolean> {
  const status = useHubStatus();
  const wasConnected = ref(status.value === 'connected');

  watch(status, (now) => {
    if (now === 'connected') {
      wasConnected.value = true;
    }
  });

  return computed(() =>
    status.value === 'reconnecting' || (wasConnected.value && status.value === 'offline'));
}

// The states of the open channel for the strip, each read only by a person who may read it.
export function useChatStatus(
  channelId: MaybeRefOrGetter<string | null>,
  display: Ref<ChatDisplay>,
) {
  const access = useChannelAccess(channelId);
  const allowed = (actionKey: string) =>
    computed(() =>
      access.can(actionKey)
        ? toValue(channelId)
        : null);

  const adsId = allowed('live-ops:ads:read');
  const adSchedule = useAdSchedule(adsId);
  const adBreak = useAdBreak(adsId);
  const shield = useShieldMode(allowed('moderation:shieldmode:read'));
  const polls = usePolls(allowed('live-ops:polls:read'));
  const predictions = usePredictions(allowed('live-ops:predictions:read'));
  const snooze = useSnoozeAd(channelId);
  const hubDown = useHubDown();
  const now = useNow({ scheduler: (tick: () => void) =>
    useIntervalFn(tick, 1000) });

  const facts = computed(() => ({
    now: now.value.getTime(),
    adSchedule: adSchedule.data.value ?? null,
    adBreak: adBreak.data.value ?? null,
    shieldOn: shield.data.value === true,
    polls: polls.data.value ?? [],
    predictions: predictions.data.value ?? [],
    hubDown: hubDown.value,
  }) as const satisfies StatusFacts);

  const active = computed<StatusItem[]>(() =>
    display.value.statusStrip
      ? activeStatus(facts.value, display.value.statusHidden)
      : []);

  // A closed item stays closed while its event lasts; once the event ends, its id is forgotten.
  const closed = ref<ReadonlySet<string>>(new Set<string>());

  watch(active, (items) => {
    const ids = new Set(items.map((item) =>
      item.id));
    const kept = [...closed.value].filter((id) =>
      ids.has(id));

    if (kept.length !== closed.value.size) {
      closed.value = new Set(kept);
    }
  });

  const items = computed<StatusItem[]>(() =>
    active.value.filter((item) =>
      !closed.value.has(item.id)));

  function close(item: StatusItem): void {
    if (item.pinned) return;

    closed.value = new Set(closed.value).add(item.id);
  }

  const actionRuns = {
    snooze: () => {
      snooze.mutate();
    },
  } as const satisfies Record<StatusAction, () => void>;

  function canRun(action: StatusAction | undefined): action is StatusAction {
    return action !== undefined && access.can(statusActionPermissions[action]);
  }

  return {
    items,
    close,
    canRun,
    run: (action: StatusAction) => {
      actionRuns[action]();
    },
    running: computed(() =>
      snooze.isPending.value),
  };
}
