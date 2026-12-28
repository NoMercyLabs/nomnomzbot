<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The sound runs away from the picture: how fast, and what to check, the most likely cause first.
// It never names a delay as the repair, because the sound keeps moving after it.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { formatNumber } from '@/lib/number';
import { hoursMinutes } from '@/lib/time';

import type { DriftAnswer } from './clapDrift';

const props = defineProps<{
  drift: Extract<DriftAnswer, { kind: 'drift' }>;
  // The sample rate of OBS in Hz. Null when OBS did not say.
  sampleRate: number | null;
}>();

const words = 'dashboard.obs.audio.delay.clap.drift';
const causes = ['rate', 'program', 'buffering'] as const;

const { locale } = useI18n();

const direction = computed(() =>
  props.drift.perHourMs > 0
    ? 'later'
    : 'earlier');

const facts = computed(() => ({
  value: Math.abs(props.drift.movedMs),
  time: hoursMinutes(props.drift.minutes * 60, locale.value),
}));

const rate = computed(() => ({
  hertz: props.sampleRate,
  kilohertz: formatNumber((props.sampleRate ?? 0) / 1000, locale.value),
}));

function whereOf(cause: typeof causes[number], program: 'obs' | 'windows'): string {
  const isRateUnknown = cause === 'rate' && props.sampleRate === null;

  return isRateUnknown
    ? `${words}.${cause}.${program}Unknown`
    : `${words}.${cause}.${program}`;
}
</script>

<template>
  <div class="flex flex-col gap-4" data-clap-drift="drift">
    <div class="flex flex-col gap-2">
      <p class="text-xl font-semibold tabular-nums">
        {{ $t(`${words}.title`, { value: Math.abs(drift.perHourMs) }) }}
      </p>
      <p class="tabular-nums">{{ $t(`${words}.${direction}`, facts) }}</p>
      <p>{{ $t(`${words}.noDelay`) }}</p>
    </div>
    <ol class="flex list-decimal flex-col gap-4 pl-5">
      <li v-for="cause in causes" :key="cause" :data-clap-cause="cause">
        <p class="font-semibold">{{ $t(`${words}.${cause}.title`) }}</p>
        <p class="mt-1">{{ $t(whereOf(cause, 'obs'), rate) }}</p>
        <p class="mt-1">{{ $t(whereOf(cause, 'windows'), rate) }}</p>
      </li>
    </ol>
    <p>{{ $t(`${words}.after`) }}</p>
  </div>
</template>
