<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Says when to clap while OBS records. The person stands in front of the camera then, so the words are large and the
// whole box fills with the accent at the moment itself: that is seen from two meters away.
import { useTimeoutFn } from '@vueuse/core';
import { ref } from 'vue';

const clapAfterMs = 2000;
const saveAfterMs = 5000;

const phase = ref<'ready' | 'clap' | 'saving'>('ready');

useTimeoutFn(() => {
  phase.value = 'clap';
}, clapAfterMs);

useTimeoutFn(() => {
  phase.value = 'saving';
}, saveAfterMs);
</script>

<template>
  <div
    role="status"
    data-clap-countdown
    :data-phase="phase"
    class="flex h-64 items-center justify-center rounded-sm bg-muted px-4 text-center font-bold text-balance
      sm:h-80 data-[phase=clap]:bg-primary data-[phase=clap]:text-primary-foreground"
  >
    <p
      :class="phase === 'saving'
        ? 'text-2xl'
        : 'text-6xl sm:text-8xl'"
    >
      {{ $t(`dashboard.obs.audio.delay.clap.recording.${phase}`) }}
    </p>
  </div>
</template>
