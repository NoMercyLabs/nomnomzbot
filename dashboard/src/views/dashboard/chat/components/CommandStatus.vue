<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// How a command message went, in words behind the message: running, refused, or what it set off.
import { useIntervalFn, useNow } from '@vueuse/core';
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type { ChatLine } from '@/api/chat';

const props = defineProps<{
  line: ChatLine;
  // A viewer sees what their own request did, never the setup behind it (pipeline name, a broken command).
  viewer?: boolean;
}>();

const { t, te } = useI18n();

// A run that reports nothing within this time is shown as finished without a result, not as running forever.
const runningLimitMs = 15_000;

const outcome = computed(() =>
  props.line.command?.outcome ?? null);

const now = useNow({ scheduler: (tick: () => void) => useIntervalFn(tick, 2_000) });
const waitedMs = computed<number>(() => now.value.getTime() - Date.parse(props.line.timestamp));
const running = computed<boolean>(() => outcome.value === null && waitedMs.value < runningLimitMs);

const refusal = computed<string | null>(() => {
  const song = outcome.value?.songRequest;

  if (song?.queued !== false)
    return outcome.value?.failure && !props.viewer
      ? t(`dashboard.chat.command.failure.${outcome.value.failure}`)
      : null;

  const key = `dashboard.chat.command.refusal.${song.refusalCode}`;

  return te(key)
    ? t(key)
    : t('dashboard.chat.command.refusal.other');
});

const effects = computed<string[]>(() =>
  (outcome.value?.effects ?? [])
    .filter((effect) => effect !== 'song_request' && !(props.viewer && effect === 'pipeline'))
    .map((effect) =>
      t(`dashboard.chat.command.effect.${effect}`, { name: outcome.value?.pipelineName ?? '' })));
</script>

<template>
  <span v-if="running" data-command-running class="text-muted-foreground">{{
    $t('dashboard.chat.command.running')
  }}</span>
  <span v-else-if="refusal" data-command-refusal class="font-medium">{{ refusal }}</span>
  <span v-else-if="effects.length > 0" data-command-effects class="text-muted-foreground">{{
    effects.join(' · ')
  }}</span>
</template>
