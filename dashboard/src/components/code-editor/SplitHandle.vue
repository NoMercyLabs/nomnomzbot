<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The drag handle on the divider between a tool window and the editor. It lies over the one-pixel divider, so it
// takes no room; the accent line shows on hover, on focus and while the drag runs.
import { computed } from 'vue';

import type { useSplitter } from './useSplitter';

const props = defineProps<{
  splitter: ReturnType<typeof useSplitter>;
  label: string;
}>();

const across = computed<boolean>(() => props.splitter.orientation === 'horizontal');
const shapeClass = computed<string>(() =>
  across.value
    ? 'h-2 w-full cursor-row-resize flex-col'
    : 'w-2 cursor-col-resize');
const lineClass = computed<string>(() =>
  across.value
    ? 'h-px w-full'
    : 'w-px');
</script>

<template>
  <div
    role="separator"
    :aria-orientation="splitter.orientation"
    tabindex="0"
    class="group relative z-10 flex shrink-0 touch-none justify-center outline-none"
    :class="shapeClass"
    :aria-label="label"
    :aria-valuenow="splitter.width.value"
    :aria-valuemin="splitter.min"
    :aria-valuemax="splitter.max()"
    data-split-handle
    @pointerdown="splitter.start"
    @pointermove="splitter.move"
    @pointerup="splitter.end"
    @pointercancel="splitter.end"
    @keydown="splitter.key"
  >
    <span
      class="rounded-full bg-transparent group-hover:bg-ring group-focus-visible:bg-ring"
      :class="[lineClass, { 'bg-ring': splitter.dragging.value }]"
    />
  </div>
</template>
