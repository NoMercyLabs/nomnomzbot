<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A text that may hold typed line breaks, one balanced block for each line: Chromium does not balance a
// text that holds a line break, so its last line could be a single word. A text without one stays bare.
import { computed } from 'vue';

const props = defineProps<{ text: string }>();

const lines = computed(() => props.text.split('\n'));
</script>

<template>
  <template v-if="lines.length > 1">
    <span
      v-for="(line, at) in lines"
      :key="at"
      data-typed-line
      class="block min-h-lh text-balance"
    >{{ line }}</span>
  </template>
  <template v-else>{{ text }}</template>
</template>
