<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// How viewers earn the currency: one rule per source (chat, follows, raids, ...).
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  ruleChange,
  useDeleteEarningRule,
  useEarningRules,
  useSaveEarningRule,
  type EarningRule,
} from '@/api/economy';
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import ResourceList from '@/components/layout/ResourceList.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { ListSortWithControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';

import RuleDialog from './RuleDialog.vue';
import RuleEditor from './RuleEditor.vue';

defineProps<{ sort: ListSortWithControl<'name' | 'amount'>; sortInHead: boolean }>();
const adding = defineModel<boolean>('adding', { required: true });

const { t, n } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const rules = useEarningRules(channelId);
const save = useSaveEarningRule(channelId);
const remove = useDeleteEarningRule(channelId);

const state = usePanelState(rules, (data: readonly EarningRule[]): boolean =>
  data.length === 0);
const usedSources = computed<string[]>(() => (rules.data.value ?? []).map((row) => row.source));

function toggle(row: EarningRule): void {
  save.mutate({ ...ruleChange(row), isEnabled: !row.isEnabled });
}

function sourceName(source: string): string {
  return t(`dashboard.economy.sources.${source}`);
}

function detailOf(row: EarningRule): string {
  const rate = Number(row.rate);
  const seconds = Number(row.unitWindowSeconds ?? 0);
  const amount = t('dashboard.economy.rules.rate', { count: rate, shown: n(rate) });

  return seconds > 0
    ? `${amount} · ${t('dashboard.economy.rules.window', { count: seconds })}`
    : amount;
}

function removeRule(row: EarningRule, close: () => void): void {
  close();
  remove.mutate(row.id);
}
</script>

<template>
  <ResourceList
    words="dashboard.economy.rules"
    pane-key="rule"
    :rows="rules.data.value ?? []"
    :state="state"
    :sort="sort"
    :sort-in-head="sortInHead"
    :name-of="(row) => sourceName(row.source)"
    :detail-of="detailOf"
    :tag-of="(row) => row.source"
    :number-of="(row) => Number(row.rate)"
    :is-off="(row) => !row.isEnabled && can('economy:earning-rules:write')"
    :can-create="can('economy:earning-rules:write')"
    @create="adding = true"
    :error="rules.error.value"
    @retry="rules.refetch()"
  >
    <template #trailing="{ row }">
      <GatedSwitch
        action="economy:earning-rules:write"
        :model-value="row.isEnabled"
        :aria-label="$t('dashboard.economy.rules.toggle', { source: sourceName(row.source) })"
        @update:model-value="toggle(row)"
      />
    </template>
    <template #editor="{ row, close }">
      <RuleEditor :key="row.id" :rule="row" @remove="removeRule(row, close)" />
    </template>
  </ResourceList>
  <RuleDialog v-model:open="adding" :used-sources="usedSources" />
</template>
