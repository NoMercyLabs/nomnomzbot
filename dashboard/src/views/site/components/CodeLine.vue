<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One line of colored code (codeTokens.ts). An empty line keeps its height.
import type { CodeToken } from './codeTokens';

defineProps<{ tokens: CodeToken[] }>();
</script>

<template>
  <span class="block min-h-lh whitespace-pre">
    <!-- list-order: the pieces of the line as the code reads -->
    <span
      v-for="(token, index) in tokens"
      :key="index"
      :style="{ color: token.color }"
    >{{ token.text }}</span>
  </span>
</template>
