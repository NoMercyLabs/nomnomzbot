<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel's giveaways with their status. The server pushes GiveawayChanged and liveSync.ts reads the lists
// again, so this list never polls.
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useDeleteGiveaway, useGiveaways, type Giveaway } from '@/api/giveaways';
import ResourceList from '@/components/layout/ResourceList.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { ListSortWithControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';
import { humanize } from '@/lib/text';

import { statusTone, type GiveawaySort } from '../giveawayStatus';
import GiveawayCreateDialog from './GiveawayCreateDialog.vue';
import GiveawayEditor from './GiveawayEditor.vue';

defineProps<{ sort: ListSortWithControl<GiveawaySort>; sortInHead: boolean }>();
const adding = defineModel<boolean>('adding', { required: true });

const { t, n } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const giveaways = useGiveaways(channelId);
const remove = useDeleteGiveaway(channelId);
const state = usePanelState(giveaways, (rows) =>
  rows.length === 0);
const actionError = ref<string | undefined>(undefined);

function numberOf(row: Giveaway, key: GiveawaySort): number {
  return key === 'entries'
    ? Number(row.entryCount)
    : Date.parse(row.createdAt);
}

function entryMode(row: Giveaway): string {
  return row.entryMode === 'keyword'
    ? t('dashboard.giveaways.keyword', { keyword: row.keyword })
    : t('dashboard.giveaways.viewerEntryMode');
}

function detailOf(row: Giveaway): string {
  const entries = Number(row.entryCount);
  const winners = Number(row.winnerCount);

  return [
    t('dashboard.giveaways.entries', { count: entries, shown: n(entries) }),
    t('dashboard.giveaways.winnerCount', { count: winners, shown: n(winners) }),
    entryMode(row),
  ].join(' · ');
}

function removeGiveaway(row: Giveaway, close: () => void): void {
  actionError.value = undefined;
  close();

  remove.mutate(row.id, {
    onError: (failure: Error): void => {
      actionError.value = errorText(failure, t);
    },
  });
}
</script>

<template>
  <ResourceList
    words="dashboard.giveaways"
    pane-key="giveaway"
    :rows="giveaways.data.value ?? []"
    :state="state"
    :sort="sort"
    :sort-in-head="sortInHead"
    :name-of="(row) => row.title"
    :detail-of="detailOf"
    :number-of="numberOf"
    :action-error="actionError"
    :can-create="can('giveaways:write')"
    @create="adding = true"
    :error="giveaways.error.value"
    @retry="giveaways.refetch()"
  >
    <template #end="{ row }">
      <StatusBadge
        :tone="statusTone(row.status)"
        :label="$t(`dashboard.giveaways.status.${row.status}`, humanize(row.status))"
      />
    </template>
    <template #editor="{ row, close }">
      <GiveawayEditor :key="row.id" :giveaway="row" @remove="removeGiveaway(row, close)" />
    </template>
  </ResourceList>
  <GiveawayCreateDialog v-model:open="adding" />
</template>
