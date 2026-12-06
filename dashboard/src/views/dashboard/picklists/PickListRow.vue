<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->

<script setup lang="ts">
// One pick list as a pickable row: its name, how many entries it holds and the helper that draws from it. Like
// every list, the row opens its list beside the list; edit and delete live in that editor.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type { PickList } from '@/api/pickLists';
import SummaryRow from '@/components/layout/SummaryRow.vue';

const props = defineProps<{ list: PickList; selected?: boolean }>();

defineEmits<{ click: [] }>();

const { t } = useI18n();

const detail = computed<string>(() =>
  [
    t('dashboard.picklists.entries', { count: props.list.items.length }),
    `{list.pick.${props.list.name}}`,
    props.list.description,
  ]
    .filter(Boolean)
    .join(' · '));
</script>

<template>
  <SummaryRow pick
              clamp
              :selected="selected"
              :title="list.name"
              :detail="detail"
              @click="$emit('click')"
  />
</template>
