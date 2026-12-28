<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What two clap tests say together while there is no drift: when to clap again, or that the sound stays in place.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { hoursMinutes } from '@/lib/time';

const props = defineProps<{
  kind: 'first' | 'tooOld' | 'restarted' | 'tooSoon' | 'steady' | 'ready';
  // Until the next clap, or between the two claps of a steady sound.
  minutes: number;
  movedMs?: number;
}>();

const { locale } = useI18n();

const time = computed(() => hoursMinutes(props.minutes * 60, locale.value));
const apartMs = computed(() => Math.abs(props.movedMs ?? 0));
</script>

<template>
  <p :data-clap-drift="kind" class="text-muted-foreground tabular-nums">
    {{ $t(`dashboard.obs.audio.delay.clap.drift.note.${kind}`, { time, value: apartMs }) }}
  </p>
</template>
