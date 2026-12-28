<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The countdowns of timed rewards that run now, above the queue. Nothing shows while none runs.
import { computed, ref } from 'vue';

import { useRewardTimerChange, useRewardTimers, type RewardTimer, type TimerAction } from '@/api/rewardTimers';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import Countdown from '@/components/layout/Countdown.vue';
import { clockLength } from '@/lib/time';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

const { can } = useCan();
const { channelId } = useCurrentChannel();
const timers = useRewardTimers(channelId);
const change = useRewardTimerChange(channelId);
const stopping = ref<RewardTimer | undefined>(undefined);
const canManage = computed<boolean>(() => can('reward:manage'));

// The bot sends the seconds left at the time it answered, so a running clock counts from that moment.
function endOf(timer: RewardTimer): number {
  return timers.dataUpdatedAt.value + Number(timer.remainingSeconds) * 1000;
}

function act(timer: RewardTimer, action: TimerAction): void {
  change.mutate({ timerId: timer.id, action });
}

function stop(): void {
  if (stopping.value !== undefined) {
    act(stopping.value, 'cancel');
  }

  stopping.value = undefined;
}

function stopOpen(open: boolean): void {
  if (!open) {
    stopping.value = undefined;
  }
}
</script>

<template>
  <section
    v-if="(timers.data.value?.length ?? 0) > 0"
    class="flex max-h-48 flex-none flex-col gap-1 overflow-y-auto border-b pb-3"
    :aria-label="$t('dashboard.channelPoints.timers.title')"
  >
    <h3 class="px-(--row-pad-x) text-sm font-medium">
      {{ $t('dashboard.channelPoints.timers.title') }}
    </h3>
    <!-- list-order: the bot lists running timers first, in the order they started -->
    <ul class="flex flex-col">
      <li
        v-for="timer in timers.data.value"
        :key="timer.id"
        :data-reward-timer="timer.id"
        class="flex flex-wrap items-center gap-x-3 gap-y-1 rounded-(--row-radius) px-(--row-pad-x) py-2"
      >
        <div class="min-w-0 flex-1">
          <p class="truncate text-sm font-medium">
            {{ timer.rewardTitle }}
          </p>
          <p class="truncate text-sm text-muted-foreground">
            {{ timer.redeemedBy }}
          </p>
        </div>
        <Countdown
          v-if="timer.status === 'running'"
          class="flex-none text-sm font-medium"
          :target="endOf(timer)"
          :label="timer.rewardTitle"
          @zero="timers.refetch()"
        />
        <span v-else data-timer-paused class="flex-none text-sm text-muted-foreground tabular-nums">
          {{ $t('dashboard.channelPoints.timers.paused', { time: clockLength(Number(timer.remainingSeconds)) }) }}
        </span>
        <div v-if="canManage" class="flex flex-none items-center gap-1">
          <Button
            v-if="timer.status === 'running'"
            variant="outline"
            size="sm"
            data-timer-pause
            @click="act(timer, 'pause')"
          >
            {{ $t('dashboard.channelPoints.timers.pause') }}
          </Button>
          <Button
            v-else
            variant="outline"
            size="sm"
            data-timer-resume
            @click="act(timer, 'resume')"
          >
            {{ $t('dashboard.channelPoints.timers.resume') }}
          </Button>
          <Button variant="ghost" size="sm" data-timer-complete @click="act(timer, 'complete')">
            {{ $t('dashboard.channelPoints.timers.complete') }}
          </Button>
          <Button variant="ghost" size="sm" data-timer-cancel @click="stopping = timer">
            {{ $t('dashboard.channelPoints.timers.cancel') }}
          </Button>
        </div>
      </li>
    </ul>
  </section>

  <ConfirmDialog
    :open="stopping !== undefined"
    :title="$t('dashboard.channelPoints.timers.cancelTitle', { title: stopping?.rewardTitle ?? '' })"
    :description="$t('dashboard.channelPoints.timers.cancelDescription')"
    :action="$t('dashboard.channelPoints.timers.cancelAction')"
    @update:open="stopOpen"
    @confirm="stop"
  />
</template>
