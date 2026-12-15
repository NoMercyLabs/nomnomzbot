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
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRouter } from 'vue-router';

import {
  isPollRunning,
  isPredictionRunning,
  usePolls,
  usePredictions,
  useTimers,
  type Poll,
  type Prediction,
  type Timer,
} from '@/api/liveOps';
import { useMusicQueue, type QueueItem } from '@/api/music';
import { useAdSchedule, useSnoozeAd, type AdSchedule } from '@/api/stream';
import Countdown from '@/components/layout/Countdown.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import BarChart from '~icons/nnz/bar-chart';
import Megaphone from '~icons/nnz/megaphone';
import NoteDouble from '~icons/nnz/note-double';
import Timer24 from '~icons/nnz/timer';

import PollDialog from './PollDialog.vue';
import PredictionDialog from './PredictionDialog.vue';
import ShoutoutSuggestions from './ShoutoutSuggestions.vue';
import TimersDialog from './TimersDialog.vue';

type Running = {
  title: string;
  kind: 'poll' | 'prediction';
  target: number | null;
};

const { t } = useI18n();
const router = useRouter();
const { channelId } = useCurrentChannel();
const { can, known } = useCan();

const adQuery = useAdSchedule(channelId);
const snooze = useSnoozeAd(channelId);
const queueQuery = useMusicQueue(channelId);
const timersQuery = useTimers(channelId);
const pollsQuery = usePolls(channelId);
const predictionsQuery = usePredictions(channelId);

const MS: number = 1000;

const timersOpen = ref(false);
const allTimers = computed<Timer[]>(() => timersQuery.data.value ?? []);

// An ad break the server did not schedule has no time; zero means none.
const ad = computed<AdSchedule | null>(() => {
  const schedule: AdSchedule | null = adQuery.data.value ?? null;

  return schedule !== null && Number(schedule.nextAdAt) > 0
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
const runningPoll = computed<Poll | null>(
  () => (pollsQuery.data.value ?? []).find(isPollRunning) ?? null,
);

// The poll the dialog shows stays there after it ends, so its final result is visible until closed.
const shownPollId = ref<string | null>(null);
const dialogPoll = computed<Poll | null>(
  () =>
    runningPoll.value ??
    (pollsQuery.data.value ?? []).find((poll) => poll.id === shownPollId.value) ??
    null,
);

watch(runningPoll, (poll: Poll | null) => {
  if (poll !== null) {
    shownPollId.value = poll.id;
  } else if (!pollOpen.value) {
    shownPollId.value = null;
  }
});

watch(pollOpen, (isOpen: boolean) => {
  if (!isOpen) {
    shownPollId.value = runningPoll.value?.id ?? null;
  }
});

const predictionOpen = ref(false);
const runningPrediction = computed<Prediction | null>(
  () => (predictionsQuery.data.value ?? []).find(isPredictionRunning) ?? null,
);

const running = computed(() => {
  const poll = runningPoll.value;

  if (poll !== null) {
    return {
      title: poll.title,
      kind: 'poll',
      target: new Date(poll.startedAt).getTime() + Number(poll.duration) * MS,
    };
  }

  const prediction = runningPrediction.value;

  if (prediction === null)
    return null;

  const open = prediction.status.toUpperCase() === 'ACTIVE';

  return {
    title: prediction.title,
    kind: 'prediction',
    target: open
      ? new Date(prediction.createdAt).getTime() + Number(prediction.predictionWindow) * MS
      : null,
  } as const satisfies Running;
});
const pollsPending = computed(() => pollsQuery.isPending.value || predictionsQuery.isPending.value);
const pollsFailed = computed(() => pollsQuery.isError.value || predictionsQuery.isError.value);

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
    <p v-if="broadcasterOnly" data-broadcaster-only class="text-sm text-muted-foreground">
      {{ t('dashboard.home.quick.broadcasterOnly') }}
    </p>
    <RowGroup>
      <div v-if="can('live-ops:ads:read')" data-quick-row="ad">
        <Skeleton v-if="adQuery.isPending.value" class="h-11 rounded-lg" />
        <SummaryRow
          v-else-if="adQuery.isError.value"
          :title="t('dashboard.home.quick.adTitle')"
          :detail="t('dashboard.home.quick.adError')"
        >
          <template #leading><Megaphone class="size-5 text-muted-foreground" /></template>
        </SummaryRow>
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
              :disabled="snoozesLeft <= 0 || snooze.isPending.value"
              @click="snooze.mutate()"
            >
              {{ t('dashboard.home.quick.snooze', { minutes: 5 }) }}
            </Button>
          </template>
        </SummaryRow>
      </div>

      <div data-quick-row="music">
        <Skeleton v-if="queueQuery.isPending.value" class="h-11 rounded-lg" />
        <SummaryRow
          v-else-if="queueQuery.isError.value"
          :title="t('dashboard.home.quick.musicTitle')"
          :detail="t('dashboard.home.quick.musicError')"
        >
          <template #leading><NoteDouble class="size-5 text-muted-foreground" /></template>
        </SummaryRow>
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
        <Skeleton v-if="timersQuery.isPending.value" class="h-11 rounded-lg" />
        <SummaryRow
          v-else-if="timersQuery.isError.value"
          :title="t('dashboard.home.quick.timersTitle')"
          :detail="t('dashboard.home.quick.timersError')"
        >
          <template #leading><Timer24 class="size-5 text-muted-foreground" /></template>
        </SummaryRow>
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

      <div
        v-if="can('live-ops:polls:read') || can('live-ops:predictions:read')"
        data-quick-row="poll"
      >
        <Skeleton v-if="pollsPending" class="h-11 rounded-lg" />
        <SummaryRow
          v-else-if="running !== null"
          :title="running.title"
          :detail="
            t(
              running.kind === 'poll'
                ? 'dashboard.home.quick.pollRunning'
                : 'dashboard.home.quick.predictionRunning',
            )
          "
        >
          <template #leading><BarChart class="size-5 text-muted-foreground" /></template>
          <template #end>
            <span class="text-sm font-medium">
              <Countdown
                v-if="running.target !== null"
                :target="running.target"
                :label="running.title"
              />
              <template v-else>{{ t('dashboard.home.quick.locked') }}</template>
            </span>
          </template>
          <template #trailing>
            <Button v-if="runningPoll !== null" variant="ghost" size="sm" @click="pollOpen = true">
              {{ t('dashboard.home.quick.pollOpen') }}
            </Button>
            <Button v-else variant="ghost" size="sm" @click="predictionOpen = true">
              {{ t('dashboard.home.quick.predictionOpen') }}
            </Button>
          </template>
        </SummaryRow>
        <SummaryRow
          v-else
          :title="t('dashboard.home.quick.pollTitle')"
          :detail="
            pollsFailed ? t('dashboard.home.quick.pollError') : t('dashboard.home.quick.pollNone')
          "
        >
          <template #leading><BarChart class="size-5 text-muted-foreground" /></template>
          <template v-if="!pollsFailed" #trailing>
            <Button
              v-if="can('live-ops:polls:write')"
              data-start-poll
              variant="outline"
              size="sm"
              @click="pollOpen = true"
            >
              {{ t('dashboard.home.quick.pollStart') }}
            </Button>
            <Button
              v-if="can('live-ops:predictions:write')"
              data-start-prediction
              variant="outline"
              size="sm"
              @click="predictionOpen = true"
            >
              {{ t('dashboard.home.quick.predictionStart') }}
            </Button>
          </template>
        </SummaryRow>
      </div>
    </RowGroup>
    <ShoutoutSuggestions v-if="can('moderation:shoutout')" :channel-id="channelId" />
    <TimersDialog v-model:open="timersOpen" :timers="allTimers" />
    <PollDialog v-model:open="pollOpen" :poll="dialogPoll" @new-poll="shownPollId = null" />
    <PredictionDialog v-model:open="predictionOpen" :prediction="runningPrediction" />
  </PanelCard>
</template>
