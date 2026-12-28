<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What the clap test found, and what the primary button of the dialog is about to do with it.
import { computed } from 'vue';

import type { ClapVerdict } from './clapVerdict';

const props = defineProps<{
  verdict: ClapVerdict;
  inputName: string;
  // The delay the input had during the recording.
  delayMs: number;
}>();

const words = 'dashboard.obs.audio.delay.clap';
const cameraSteps = ['filters', 'add', 'delay'] as const;

const title = computed(() => {
  if (props.verdict.kind === 'inSync')
    return 'inSync';

  return props.verdict.lateMs > 0
    ? 'late'
    : 'early';
});

const apartMs = computed(() => Math.abs(props.verdict.lateMs));
</script>

<template>
  <div class="flex flex-col gap-2" :data-clap-verdict="verdict.kind">
    <p class="text-xl font-semibold tabular-nums">
      {{ $t(`${words}.result.${title}`, { value: apartMs }) }}
    </p>
    <p v-if="verdict.kind === 'inSync'">
      {{ $t(`${words}.inSync.text`, { value: apartMs }) }}
    </p>
    <p v-else-if="verdict.kind === 'change'">
      {{ $t(`${words}.change.text`, { name: inputName, before: delayMs, value: verdict.delayMs }) }}
    </p>
    <template v-else-if="verdict.kind === 'soundTooLate'">
      <p>{{ $t(`${words}.soundTooLate.text`) }}</p>
      <ol class="flex list-decimal flex-col gap-2 pl-5">
        <li v-for="cameraStep in cameraSteps" :key="cameraStep">
          {{ $t(`${words}.soundTooLate.${cameraStep}`, { value: verdict.pictureDelayMs }) }}
        </li>
      </ol>
    </template>
    <p v-else>{{ $t(`${words}.soundTooEarly.text`) }}</p>
  </div>
</template>
