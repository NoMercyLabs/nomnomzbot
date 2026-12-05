<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The drag handle between a side panel and the editor. It fills the gap between them; the line shows on hover,
// on focus and while the drag runs.
import type { useSplitter } from './useSplitter';

defineProps<{
  splitter: ReturnType<typeof useSplitter>;
  label: string;
}>();
</script>

<template>
  <div
    role="separator"
    aria-orientation="vertical"
    tabindex="0"
    class="group -mx-2 flex w-2 shrink-0 cursor-col-resize touch-none justify-center outline-none"
    :aria-label="label"
    :aria-valuenow="splitter.width.value"
    :aria-valuemin="splitter.min"
    :aria-valuemax="splitter.max"
    data-split-handle
    @pointerdown="splitter.start"
    @pointermove="splitter.move"
    @pointerup="splitter.end"
    @pointercancel="splitter.end"
    @keydown="splitter.key"
  >
    <span
      class="w-px rounded-full bg-transparent group-hover:bg-border group-focus-visible:bg-border"
      :class="{ 'bg-border': splitter.dragging.value }"
    />
  </div>
</template>
