<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A count in a tight spot: exact under a thousand, short above it ("1.2k"). A short count shows the exact number
// on hover, and a screen reader reads the exact one.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { formatCount, formatNumber } from '@/lib/number';

const props = defineProps<{ value: number }>();

const { locale } = useI18n();
const short = computed<string>(() => formatCount(props.value, locale.value));
const exact = computed<string>(() => formatNumber(props.value, locale.value));
</script>

<template>
  <span v-if="short === exact" class="tabular-nums">{{ exact }}</span>
  <span v-else class="tabular-nums" :title="exact">
    <span aria-hidden="true">{{ short }}</span>
    <span class="sr-only">{{ exact }}</span>
  </span>
</template>
