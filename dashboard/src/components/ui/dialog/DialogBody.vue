<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The part between the header and the footer that scrolls, so the title and the buttons stay in view.
// A grid, not a flex column: a flex column squashes a child that hides its overflow.
import type { HTMLAttributes } from 'vue'
import { cn } from '@/lib/utils'

const props = defineProps<{
  class?: HTMLAttributes['class']
}>()
</script>

<template>
  <!-- The negative margins keep the scrollbar at the dialog edge and leave room for a focus line. -->
  <div
    data-slot="dialog-body"
    :class="cn('-mx-6 -my-1 grid min-h-0 flex-1 auto-rows-max grid-cols-1 gap-6 overflow-y-auto px-6 py-1', props.class)"
  >
    <slot />
  </div>
</template>
