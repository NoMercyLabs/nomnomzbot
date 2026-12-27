<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Who entered the open giveaway, with the tickets each viewer holds.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useGiveawayEntries, type GiveawayEntry } from '@/api/giveaways';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { sortedByText } from '@/lib/order';

const props = defineProps<{ giveawayId: string }>();

const { t, n } = useI18n();
const { channelId } = useCurrentChannel();
const entries = useGiveawayEntries(channelId, () => props.giveawayId);
const state = usePanelState(entries, (rows) =>
  rows.length === 0);
const sortedEntries = computed(() =>
  sortedByText(entries.data.value ?? [], (entry) => entry.viewerDisplayName));

function ticketsOf(entry: GiveawayEntry): string {
  const count = Number(entry.ticketCount);

  return t('dashboard.giveaways.entryList.tickets', { count, shown: n(count) });
}
</script>

<template>
  <PanelCard
    bare
    :title="$t('dashboard.giveaways.entryList.title')"
    :state="state"
    :empty-text="$t('dashboard.giveaways.entryList.empty')"
    :error-text="$t('dashboard.giveaways.entryList.error')"
    :error="entries.error.value"
    @retry="entries.refetch()"
  >
    <RowGroup>
      <SummaryRow
        v-for="entry in sortedEntries"
        :key="entry.id"
        data-entry-row
        :title="entry.viewerDisplayName"
        :detail="ticketsOf(entry)"
      />
    </RowGroup>
  </PanelCard>
</template>
