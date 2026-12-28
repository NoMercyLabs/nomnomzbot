<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The viewers' wallets: who holds how much. A moderator with the keys can freeze a wallet (it stops
// earning and spending) or adjust its balance with a reason. The server searches and sorts.
import { refDebounced } from '@vueuse/core';
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useAccounts, useFreezeAccount, type AccountSort, type CurrencyAccount } from '@/api/economy';
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import ResourceList from '@/components/layout/ResourceList.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { ListSortWithControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';

import BalanceEditor from './BalanceEditor.vue';

const props = defineProps<{ sort: ListSortWithControl<AccountSort>; sortInHead: boolean }>();

const SEARCH_PAUSE_MS = 250;

const { t, n } = useI18n();
const { channelId } = useCurrentChannel();

const search = ref('');
const typed = refDebounced(search, SEARCH_PAUSE_MS);
const accounts = useAccounts(channelId, typed, () => ({
  key: props.sort.key.value,
  direction: props.sort.direction.value,
}));
const freeze = useFreezeAccount(channelId);

const state = usePanelState(accounts, (data: readonly CurrencyAccount[]): boolean =>
  data.length === 0);

function detailOf(row: CurrencyAccount): string {
  return t('dashboard.economy.balances.lifetime', {
    earned: n(Number(row.lifetimeEarned)),
    spent: n(Number(row.lifetimeSpent)),
  });
}

function toggle(row: CurrencyAccount): void {
  freeze.mutate({ viewerUserId: row.viewerUserId, frozen: !row.isFrozen });
}
</script>

<template>
  <ResourceList
    v-model:search="search"
    :searched="typed"
    words="dashboard.economy.balances"
    pane-key="account"
    :rows="accounts.data.value ?? []"
    :state="state"
    :sort="sort"
    :sort-in-head="sortInHead"
    :name-of="(row) => row.viewerDisplayName"
    :detail-of="detailOf"
    :error="accounts.error.value"
    @retry="accounts.refetch()"
  >
    <template #end="{ row }">
      <StatusBadge v-if="row.isFrozen" tone="off" :label="$t('dashboard.economy.balances.frozen')" />
      <span class="text-sm font-medium tabular-nums">{{ n(Number(row.balance)) }}</span>
    </template>
    <template #trailing="{ row }">
      <GatedSwitch
        action="economy:account:freeze"
        :model-value="row.isFrozen"
        :aria-label="$t('dashboard.economy.balances.freeze', { name: row.viewerDisplayName })"
        @update:model-value="toggle(row)"
      />
    </template>
    <template #editor="{ row }">
      <BalanceEditor :key="row.id" :account="row" />
    </template>
  </ResourceList>
</template>
