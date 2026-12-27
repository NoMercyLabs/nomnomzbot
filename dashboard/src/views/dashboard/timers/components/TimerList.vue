<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel's timers: a search box and one row per timer. The open timer is the `selected` id.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useTimers, useToggleTimer, type Timer } from '@/api/liveOps';
import ListPanel from '@/components/layout/ListPanel.vue';
import ListSort from '@/components/layout/ListSort.vue';
import EmptyState from '@/components/layout/EmptyState.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Switch } from '@/components/ui/switch';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { recordSortValue, type ListSortWithControl, type RecordSortKey } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';

const props = defineProps<{
  selected: string | null;
  sort: ListSortWithControl<RecordSortKey>;
  // On a phone the page has no bar, so the sort sits in this list's head.
  sortInHead: boolean;
}>();
const emit = defineEmits<{ pick: [id: string]; create: [] }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const timers = useTimers(channelId);
const toggle = useToggleTimer(channelId);

const search = ref('');

const panel = usePanelState(timers, (data: Timer[]): boolean =>
  data.length === 0);

const rows = computed<Timer[]>(() => {
  const needle = search.value.trim().toLowerCase();

  const found = (timers.data.value ?? []).filter((row): boolean =>
    row.name.toLowerCase().includes(needle));

  return props.sort.sorted(found, (row, key) =>
    recordSortValue({ ...row, lastRanAt: row.lastFiredAt }, key));
});

function detailOf(row: Timer): string {
  const cadence = row.fireOnce
    ? t('dashboard.timers.list.once')
    : t('dashboard.timers.list.every', { count: Number(row.intervalMinutes) });

  return `${cadence} · ${t('dashboard.timers.list.messages', { count: Number(row.messageCount) })}`;
}
</script>

<template>
  <div class="flex min-h-0 flex-1 flex-col gap-3">
    <ListPanel
      v-model="search"
      :title="$t('dashboard.timers.list.title')"
      :placeholder="$t('dashboard.timers.list.search')"
      :count="$t('dashboard.timers.list.count', { count: rows.length })"
      :state="panel"
      :error-text="$t('dashboard.timers.list.error')"
      :error="timers.error.value"
      @retry="timers.refetch()"
    >
      <template v-if="sortInHead" #actions>
        <ListSort v-bind="sort.control.value" />
      </template>
      <template #empty>
        <EmptyState kind="none" :description="$t('dashboard.timers.list.empty')">
          <template v-if="can('timers:write')" #action>
            <Button type="button" size="sm" variant="outline" @click="emit('create')">{{
              $t('dashboard.timers.list.makeFirst')
            }}</Button>
          </template>
        </EmptyState>
      </template>
      <EmptyState
        v-if="rows.length === 0"
        kind="noMatch"
        :description="$t('dashboard.timers.list.noMatch')"
      />
      <SummaryRow
        v-for="row in rows"
        :key="row.id"
        pick
        :selected="row.id === selected"
        :title="row.name"
        :detail="detailOf(row)"
        data-timer-row
        :data-timer-name="row.name"
        @click="emit('pick', row.id)"
      >
        <template v-if="!row.isEnabled" #end>
          <StatusBadge tone="off" :label="$t('dashboard.timers.list.off')" />
        </template>
        <template v-if="can('timers:write')" #trailing>
          <Switch
            :model-value="row.isEnabled"
            :aria-label="row.name"
            @update:model-value="toggle.mutate(row.id)"
          />
        </template>
      </SummaryRow>
    </ListPanel>
  </div>
</template>
