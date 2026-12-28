<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One OBS output as one dense row: its name with the state and timer under it, and the actions at the end.
// The buttons move under the text only when the panel is too narrow for both.
defineProps<{
  name: string;
  state: string;
  // Lit while the output runs: the state text takes the foreground color, otherwise it is muted.
  on: boolean;
  timer?: string;
}>();
</script>

<template>
  <div data-output-row class="flex min-h-12 flex-wrap items-center gap-x-3 gap-y-1.5 px-(--row-pad-x) py-1.5">
    <div class="min-w-0 flex-1 basis-32">
      <p class="truncate text-sm font-medium">{{ name }}</p>
      <p class="flex gap-1.5 text-xs">
        <span
          data-output-state
          class="min-w-0 truncate"
          :class="on ? 'text-foreground' : 'text-muted-foreground'"
        >
          {{ state }}
        </span>
        <span
          v-if="timer"
          data-output-timer
          class="shrink-0 tabular-nums text-muted-foreground"
        >
          {{ timer }}
        </span>
      </p>
    </div>
    <!-- The buttons wrap among themselves when one line cannot hold them all. -->
    <div class="ml-auto flex max-w-full flex-wrap items-center justify-end gap-2">
      <slot />
    </div>
  </div>
</template>
