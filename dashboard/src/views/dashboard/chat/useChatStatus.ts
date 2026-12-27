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

import { useDocumentVisibility, useIntervalFn, useNow, useTimeoutFn } from '@vueuse/core';
import { computed, ref, watch, type MaybeRefOrGetter, type Ref } from 'vue';

import { useChannelAccess } from '@/api/access';
import { usePolls, usePredictions } from '@/api/liveOps';
import { useCancelRaid, useOutgoingRaid } from '@/api/raids';
import { useAdSchedule, useSnoozeAd } from '@/api/stream';
import { channelIdWhen } from '@/composables/useCan';
import { adBreakKey, type AdBreak } from '@/realtime/adBreak';
import { useHubCache } from '@/realtime/hubCache';
import { useHubStatus } from '@/realtime/hubStatus';

import type { ChatDisplay } from './chatDisplay';
import {
  activeStatus,
  statusActionPermissions,
  type StatusAction,
  type StatusFacts,
  type StatusItem,
} from './statusStrip';

// A shorter drop repairs itself before a person needs to know.
const quietDrop = 5_000;

// The hub is "offline" before its first start too, so only a drop after a connection counts as lost. A phone cuts
// the link whenever the page leaves the screen, so only time in front of the person counts.
function useHubDown(): Ref<boolean> {
  const status = useHubStatus();
  const visibility = useDocumentVisibility();
  const wasConnected = ref(status.value === 'connected');
  const lost = ref(false);
  const { start, stop } = useTimeoutFn(() => {
    lost.value = true;
  }, quietDrop, { immediate: false });

  watch(status, (now) => {
    if (now === 'connected') {
      wasConnected.value = true;
    }
  });

  const down = computed(() =>
    status.value === 'reconnecting' ||
    status.value === 'refused' ||
    (wasConnected.value && status.value === 'offline'));

  watch(() => down.value && visibility.value !== 'hidden', (seenDown) => {
    lost.value = false;
    stop();

    if (seenDown) {
      start();
    }
  }, { immediate: true });

  return lost;
}

// The states of the open channel for the strip, each read only by a person who may read it.
export function useChatStatus(
  channelId: MaybeRefOrGetter<string | null>,
  display: Ref<ChatDisplay>,
) {
  const access = useChannelAccess(channelId);
  const allowed = (actionKey: string) =>
    channelIdWhen(access, channelId, actionKey);

  const adsId = allowed('live-ops:ads:read');
  const adSchedule = useAdSchedule(adsId);
  const adBreak = useHubCache<AdBreak>(adBreakKey, adsId);
  const polls = usePolls(allowed('live-ops:polls:read'));
  const predictions = usePredictions(allowed('live-ops:predictions:read'));
  const outgoingRaid = useOutgoingRaid(allowed('live-ops:raids:read'));
  const snooze = useSnoozeAd(channelId);
  const cancelRaid = useCancelRaid(channelId);
  const hubDown = useHubDown();
  const now = useNow({ scheduler: (tick: () => void) =>
    useIntervalFn(tick, 1000) });

  const facts = computed(() => ({
    now: now.value.getTime(),
    outgoingRaid: outgoingRaid.data.value ?? null,
    adSchedule: adSchedule.data.value ?? null,
    adBreak: adBreak.data.value ?? null,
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
    cancelRaid: () => {
      cancelRaid.mutate();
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
      snooze.isPending.value || cancelRaid.isPending.value),
  };
}
