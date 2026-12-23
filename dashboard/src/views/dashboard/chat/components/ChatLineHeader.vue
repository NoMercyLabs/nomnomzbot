<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The small row above a line that says what is special about it: an optional icon, one label, quiet meta.
// A normal line's hints and every special line draw it, so they all read the same.
import { lineToneIcon, type LineTone } from '../lineTone';

withDefaults(defineProps<{ tone?: LineTone }>(), { tone: 'neutral' });
</script>

<template>
  <p data-line-header class="flex items-center gap-1.5 text-xs/5 text-muted-foreground">
    <!-- One box for every icon size, so all labels start at the same edge. -->
    <span
      v-if="$slots.icon"
      data-header-icon
      class="flex size-5 flex-none items-center justify-center"
      :class="lineToneIcon[tone]"
      aria-hidden="true"
    >
      <slot name="icon" />
    </span>
    <slot name="label" />
    <slot name="meta" />
  </p>
</template>
