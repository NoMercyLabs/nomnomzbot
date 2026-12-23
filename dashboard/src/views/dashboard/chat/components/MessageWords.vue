<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The last plain words of a message, with its ending kept on one line. An ending wider than the whole line wraps.
import { computed } from 'vue';

import { splitEnding } from '../messageEnding';

const props = defineProps<{ text: string }>();

const words = computed(() =>
  splitEnding(props.text));
</script>

<template>
  {{ words.start }}<span v-if="words.ending" class="inline-block max-w-full">{{ words.ending }}</span>{{ words.rest }}
</template>
