<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What the Music Player page in OBS says stops it. The warning stays until the source is refreshed.
import { useIntervalFn } from '@vueuse/core';
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import InlineNotice from '@/components/layout/InlineNotice.vue';
import { musicPlayerProblemKey } from './musicPlayerProblems';
import { useMusicPlayerOverlay } from './useMusicPlayerOverlay';

// The player reports a fault without a live event, so the list is read again this often.
const REREAD_MS = 30_000;

const { t } = useI18n();
const { player, reread } = useMusicPlayerOverlay();

useIntervalFn(reread, REREAD_MS);

const problemKey = computed<string | null>(() => {
  const widget = player.value?.widget;

  return widget?.isEnabled && widget.lastRuntimeError
    ? musicPlayerProblemKey(widget.lastRuntimeError)
    : null;
});
</script>

<template>
  <InlineNotice
    v-if="problemKey"
    tone="warning"
    :title="t('dashboard.music.playerProblem.title')"
    data-music-player-problem
    class="mx-6 mt-4 flex-none max-md:mx-4"
  >
    <p class="m-0">
      {{ t(problemKey) }}
    </p>
  </InlineNotice>
</template>
