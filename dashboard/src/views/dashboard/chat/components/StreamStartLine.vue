<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The hard line where this stream's chat begins. Everything above it is the chat before the stream.
import { computed } from 'vue';

import { useTime } from '@/composables/useTime';

import type { ChatDisplay } from '../chatDisplay';

const props = defineProps<{
  startedAt: string;
  display: ChatDisplay;
}>();

const clock = useTime();

const stamp = computed<string>(() => {
  if (props.display.timestamps === 'off')
    return '';

  return props.display.timestamps === '12'
    ? clock.time12(props.startedAt)
    : clock.time24(props.startedAt);
});
</script>

<template>
  <div :data-line-id="`stream-start:${startedAt}`" data-stream-start class="flex items-center gap-3 px-3 py-2">
    <span aria-hidden="true" class="h-0.5 flex-1 bg-foreground" />
    <span class="flex-none text-xs font-semibold text-foreground">
      {{ $t('dashboard.chat.streamStart.label') }}
      <time v-if="stamp" class="font-normal text-muted-foreground tabular-nums" :datetime="startedAt">{{ stamp }}</time>
    </span>
    <span aria-hidden="true" class="h-0.5 flex-1 bg-foreground" />
  </div>
</template>
