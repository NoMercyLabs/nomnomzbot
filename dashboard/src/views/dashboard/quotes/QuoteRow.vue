<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One quote as a pickable row: its number in a muted column, the line, then who said it, the game and the date.
// Like every list, a row opens its quote beside the list; edit and delete live in that editor.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type { Quote } from '@/api/quotes';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { shortDate } from '@/lib/time';

const props = defineProps<{ quote: Quote; selected?: boolean }>();

defineEmits<{ click: [] }>();

const { t, n, locale } = useI18n();

const label = computed<string>(() =>
  t('dashboard.quotes.numberLabel', { number: n(Number(props.quote.number)) }));

const attribution = computed<string>(() => {
  const when = props.quote.quotedAt
    ? shortDate(props.quote.quotedAt, locale.value)
    : '';

  return [props.quote.quotedDisplayName, props.quote.contextGame, when].filter(Boolean).join(' · ');
});
</script>

<template>
  <!-- A quote is a whole sentence: its lines fill the column, and still never end on one lone word. -->
  <SummaryRow class="**:text-pretty"
              pick
              clamp
              :selected="selected"
              :title="quote.text"
              :detail="attribution"
              @click="$emit('click')"
  >
    <template #leading>
      <span class="min-w-10 flex-none text-sm text-muted-foreground tabular-nums">{{ label }}</span>
    </template>
  </SummaryRow>
</template>
