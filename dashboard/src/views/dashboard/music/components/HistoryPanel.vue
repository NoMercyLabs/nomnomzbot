<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The latest accepted song requests, newest first. A row rebuilt from the journal has no title yet.

import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import NoteDouble from '~icons/nnz/note-double';

import { useMusicHistory, type SongHistoryItem } from '@/api/music';
import DateTime from '@/components/layout/DateTime.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import UserName from '@/components/layout/UserName.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';

type HistorySort = 'created' | 'name' | 'requester';

const { t } = useI18n();
const { channelId } = useCurrentChannel();

const query = useMusicHistory(channelId);
const state = usePanelState(
  query,
  (rows: SongHistoryItem[]): boolean => rows.length === 0,
);

// Newest request first until a person picks another order.
const sort = useListSortControl<HistorySort>('music-history', () => [
  {
    value: 'created',
    label: t('listSort.keys.created'),
    newestFirst: true,
  },
  { value: 'name', label: t('listSort.keys.name') },
  { value: 'requester', label: t('listSort.keys.requester') },
]);

const rows = computed<SongHistoryItem[]>(() =>
  sort.sorted(query.data.value ?? [], (item, key) => {
    switch (key) {
      case 'name':
        return item.trackName ?? '';
      case 'requester':
        return item.requesterName ?? '';
      case 'created':
        return Date.parse(item.requestedAt);
    }
  }));
</script>

<template>
  <PanelCard
    :title="$t('dashboard.music.history.title')"
    :state="state"
    :empty-text="$t('dashboard.music.history.empty')"
    :error-text="$t('dashboard.music.history.error')"
    :error="query.error.value"
    @retry="query.refetch()"
  >
    <template #actions>
      <ListSort v-bind="sort.control.value" :row-count="rows.length" />
    </template>
    <SummaryRow
      v-for="(item, index) in rows"
      :key="`${item.requestedAt}-${index}`"
      :title="item.trackName || $t('dashboard.music.history.unknownTrack')"
      :detail="item.artist || undefined"
      data-history-item
    >
      <template #leading>
        <span
          class="flex size-9 flex-none items-center justify-center rounded-md bg-muted text-muted-foreground"
          aria-hidden="true"
        >
          <NoteDouble class="size-5" />
        </span>
      </template>
      <template #end>
        <span class="flex flex-none flex-col items-end text-xs text-muted-foreground">
          <UserName
            :user-id="item.requesterId"
            :platform="item.requesterPlatform"
            :name="item.requesterName"
            :color="item.requesterColor"
          />
          <DateTime :value="item.requestedAt" variant="dateTimeShort" />
        </span>
      </template>
    </SummaryRow>
    <template #footer>
      <span class="text-xs text-muted-foreground" data-history-count>
        {{ $t('dashboard.music.history.showing', { count: query.data.value?.length ?? 0 }) }}
      </span>
    </template>
  </PanelCard>
</template>
