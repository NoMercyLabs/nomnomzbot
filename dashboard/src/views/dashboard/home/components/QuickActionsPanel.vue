<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Four rows of what the streamer may want next: the ad break (with Snooze), the song queue,
// the timers and a running poll or prediction. Each row reads its own source, so one failing
// source shows its own line and the others still render. Nothing here is invented: a source
// with no data says so.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRouter } from 'vue-router';

import { useTimers, type Timer } from '@/api/liveOps';
import { useMusicQueue, type QueueItem } from '@/api/music';
import { useAdSchedule, useSnoozeAd, type AdSchedule } from '@/api/stream';
import Countdown from '@/components/layout/Countdown.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { useRunningLiveOps } from '@/composables/useRunningLiveOps';
import { useShownPoll } from '@/composables/useShownPoll';
import Megaphone from '~icons/nnz/megaphone';
import NoteDouble from '~icons/nnz/note-double';
import Timer24 from '~icons/nnz/timer';

import PollDialog from './PollDialog.vue';
import PredictionDialog from './PredictionDialog.vue';
import QuickPollRow from './QuickPollRow.vue';
import type { Running } from './quickPollRow';
import ShoutoutSuggestions from './ShoutoutSuggestions.vue';
import TimersDialog from './TimersDialog.vue';

const { t } = useI18n();
const router = useRouter();
const { channelId } = useCurrentChannel();
const { can, known } = useCan();

const adQuery = useAdSchedule(channelId);
const snooze = useSnoozeAd(channelId);
const queueQuery = useMusicQueue(channelId);
const timersQuery = useTimers(channelId);
const adState = usePanelState(adQuery);
const queueState = usePanelState(queueQuery);
const timersState = usePanelState(timersQuery);

const MS: number = 1000;

const timersOpen = ref(false);
const allTimers = computed<Timer[]>(() => timersQuery.data.value ?? []);

// Zero means no ad is planned, and so does a time that has passed: Twitch can still name an ad that ran.
const ad = computed<AdSchedule | null>(() => {
  const schedule: AdSchedule | null = adQuery.data.value ?? null;

  return schedule !== null && Number(schedule.nextAdAt) * MS > Date.now()
    ? schedule
    : null;
});
const snoozesLeft = computed(() => Number(ad.value?.snoozeCount ?? 0));
const adMinutes = computed(() => Math.round(Number(ad.value?.duration ?? 0) / 60));
const adDetail = computed<string>(() =>
  [
    t('dashboard.home.quick.adLength', { minutes: adMinutes.value }),
    t('dashboard.home.quick.snoozesLeft', { count: snoozesLeft.value }),
  ].join(' · '),
);

const queue = computed<QueueItem[]>(() => queueQuery.data.value?.queue ?? []);
const senders = computed<string[]>(() => [
  ...new Set(
    queue.value
      .map((item): string | null => item.requestedBy ?? null)
      .filter((n): n is string => n !== null),
  ),
]);
const queueDetail = computed<string>(() => {
  const waiting: string = t('dashboard.home.quick.waiting', { count: queue.value.length });
  const everyoneNamed =
    senders.value.length === 1 &&
    queue.value.every((item) => item.requestedBy === senders.value[0]);

  return everyoneNamed
    ? `${waiting} · ${t('dashboard.home.quick.allSentBy', { name: senders.value[0] })}`
    : waiting;
});

// The server sends no next-fire time, so the next timer is the enabled one whose last fire plus interval comes first.
function dueAt(timer: Timer): number {
  return (
    new Date(timer.lastFiredAt ?? timer.createdAt).getTime() +
      Number(timer.intervalMinutes) * 60 * MS
  );
}

const enabledTimers = computed<Timer[]>(() =>
  (timersQuery.data.value ?? []).filter((timer) => timer.isEnabled),
);
const nextTimer = computed<Timer | null>(
  () => [...enabledTimers.value].sort((a: Timer, b: Timer) => dueAt(a) - dueAt(b))[0] ?? null,
);

const pollOpen = ref(false);
const {
  polls,
  poll: runningPoll,
  prediction: runningPrediction,
  state: pollState,
  error: pollError,
  retry: retryPolls,
} = useRunningLiveOps();

const dialogPoll = useShownPoll(runningPoll, polls, pollOpen);
const shownPoll = dialogPoll.shown;

const predictionOpen = ref(false);

// A poll and a prediction can run at the same time; each gets its own row.
const running = computed<Running[]>(() => {
  const rows: Running[] = [];
  const poll = runningPoll.value;
  const prediction = runningPrediction.value;

  if (poll !== null) {
    rows.push({
      title: poll.title,
      kind: 'poll',
      target: new Date(poll.startedAt).getTime() + Number(poll.duration) * MS,
    });
  }

  if (prediction !== null) {
    const open = prediction.status.toUpperCase() === 'ACTIVE';

    rows.push({
      title: prediction.title,
      kind: 'prediction',
      target: open
        ? new Date(prediction.createdAt).getTime() + Number(prediction.predictionWindow) * MS
        : null,
    });
  }

  return rows;
});
const pollShown = computed<boolean>(
  () => can('live-ops:polls:read') || can('live-ops:predictions:read'),
);

// A moderator on a channel that has not signed up cannot read ads, polls or predictions: say so once, in plain words.
const broadcasterOnly = computed<boolean>(
  () =>
    known.value &&
    !can('live-ops:ads:read') &&
    !can('live-ops:polls:read') &&
    !can('live-ops:predictions:read'),
);

const musicLinked = computed<boolean>(() => router.hasRoute('dashboard-music'));
</script>

<template>
  <PanelCard :title="t('dashboard.home.quick.title')">
    <p v-if="broadcasterOnly" data-broadcaster-only class="px-(--row-pad-x) text-sm text-muted-foreground">
      {{ t('dashboard.home.quick.broadcasterOnly') }}
    </p>
    <RowGroup>
      <!-- A running poll or prediction ends by itself, so it leads; the offer to start one comes last. -->
      <QuickPollRow
        v-if="pollShown && running.length > 0"
        :running="running"
        :state="pollState"
        :error="pollError"
        @retry="retryPolls"
        @open-poll="pollOpen = true"
        @open-prediction="predictionOpen = true"
      />

      <div v-if="can('live-ops:ads:read')" data-quick-row="ad">
        <Skeleton v-if="adState === 'loading'" class="h-11 rounded-lg" />
        <InlineNotice
          v-else-if="adState === 'error'"
          tone="error"
          :error="adQuery.error.value"
          compact
          class="px-(--row-pad-x) py-2"
          @retry="adQuery.refetch()"
        >
          {{ t('dashboard.home.quick.adError') }}
        </InlineNotice>
        <SummaryRow
          v-else-if="ad === null"
          :title="t('dashboard.home.quick.adTitle')"
          :detail="t('dashboard.home.quick.adNone')"
        >
          <template #leading><Megaphone class="size-5 text-muted-foreground" /></template>
        </SummaryRow>
        <SummaryRow v-else :title="t('dashboard.home.quick.adTitle')" :detail="adDetail">
          <template #leading><Megaphone class="size-5 text-muted-foreground" /></template>
          <template #end>
            <span class="text-sm font-medium">
              <Countdown
                :target="Number(ad.nextAdAt) * MS"
                :label="t('dashboard.home.quick.adTitle')"
              />
            </span>
          </template>
          <template v-if="can('live-ops:ads:write')" #trailing>
            <Button
              data-snooze-ad
              variant="outline"
              size="sm"
              :loading="snooze.isPending.value"
              :disabled-reason="snoozesLeft <= 0 ? $t('common.off.noSnoozes') : undefined"
              @click="snooze.mutate()"
            >
              {{ t('dashboard.home.quick.snooze', { minutes: 5 }) }}
            </Button>
          </template>
        </SummaryRow>
      </div>

      <div data-quick-row="music">
        <Skeleton v-if="queueState === 'loading'" class="h-11 rounded-lg" />
        <InlineNotice
          v-else-if="queueState === 'error'"
          tone="error"
          :error="queueQuery.error.value"
          compact
          class="px-(--row-pad-x) py-2"
          @retry="queueQuery.refetch()"
        >
          {{ t('dashboard.home.quick.musicError') }}
        </InlineNotice>
        <SummaryRow
          v-else
          :title="t('dashboard.home.quick.musicTitle')"
          :detail="queue.length > 0 ? queueDetail : t('dashboard.home.quick.musicEmpty')"
        >
          <template #leading><NoteDouble class="size-5 text-muted-foreground" /></template>
          <template v-if="musicLinked && queue.length > 0" #trailing>
            <Button variant="ghost" size="sm" as-child>
              <RouterLink :to="{ name: 'dashboard-music' }">{{
                t('dashboard.home.quick.openQueue')
              }}</RouterLink>
            </Button>
          </template>
        </SummaryRow>
      </div>

      <div v-if="can('timers:read')" data-quick-row="timers">
        <Skeleton v-if="timersState === 'loading'" class="h-11 rounded-lg" />
        <InlineNotice
          v-else-if="timersState === 'error'"
          tone="error"
          :error="timersQuery.error.value"
          compact
          class="px-(--row-pad-x) py-2"
          @retry="timersQuery.refetch()"
        >
          {{ t('dashboard.home.quick.timersError') }}
        </InlineNotice>
        <SummaryRow
          v-else-if="nextTimer === null"
          :title="t('dashboard.home.quick.timersTitle')"
          :detail="t('dashboard.home.quick.timersNone')"
        >
          <template #leading><Timer24 class="size-5 text-muted-foreground" /></template>
          <template v-if="allTimers.length > 0" #trailing>
            <Button variant="ghost" size="sm" @click="timersOpen = true">
              {{ t('dashboard.home.quick.openTimers') }}
            </Button>
          </template>
        </SummaryRow>
        <SummaryRow
          v-else
          :title="t('dashboard.home.quick.timersOn', { count: enabledTimers.length })"
          :detail="t('dashboard.home.quick.nextTimer', { name: nextTimer.name })"
        >
          <template #leading><Timer24 class="size-5 text-muted-foreground" /></template>
          <template #trailing>
            <Button variant="ghost" size="sm" @click="timersOpen = true">
              {{ t('dashboard.home.quick.openTimers') }}
            </Button>
          </template>
        </SummaryRow>
      </div>

      <QuickPollRow
        v-if="pollShown && running.length === 0"
        :running="running"
        :state="pollState"
        :error="pollError"
        @retry="retryPolls"
        @open-poll="pollOpen = true"
        @open-prediction="predictionOpen = true"
      />
    </RowGroup>
    <ShoutoutSuggestions v-if="can('moderation:shoutout')" :channel-id="channelId" />
    <TimersDialog v-model:open="timersOpen" :timers="allTimers" />
    <PollDialog v-model:open="pollOpen" :poll="shownPoll" @new-poll="dialogPoll.forget" />
    <PredictionDialog v-model:open="predictionOpen" :prediction="runningPrediction" />
  </PanelCard>
</template>
