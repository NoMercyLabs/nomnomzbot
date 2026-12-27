<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel's chat filters: each one a regex, a list of blocked terms or a link policy, with the action the bot
// takes on a match.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useChatFilters,
  useDeleteChatFilter,
  useToggleChatFilter,
  type ChatFilter,
} from '@/api/chatFilters';
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PageCreateButton from '@/components/layout/PageCreateButton.vue';
import ResourceList from '@/components/layout/ResourceList.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useScreenFrom } from '@/composables/useLayout';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';

import type { ChatFilterSort } from './chatFilterDraft';
import ChatFilterCreateDialog from './components/ChatFilterCreateDialog.vue';
import ChatFilterEditor from './components/ChatFilterEditor.vue';

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();

const filters = useChatFilters(channelId);
const toggle = useToggleChatFilter(channelId);
const remove = useDeleteChatFilter(channelId);

const state = usePanelState(filters, (list) =>
  list.length === 0);
const rows = computed(() => filters.data.value ?? []);

const tablet = useScreenFrom('tablet');
// The bot checks the filters oldest first, so that is what the list opens in.
const sort = useListSortControl<ChatFilterSort>('chat-filters', () => [
  { value: 'run', label: t('dashboard.settings.chatFilters.sortRun') },
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'matches',
    label: t('dashboard.settings.chatFilters.sortMatches'),
    newestFirst: true,
  },
]);

const sortNumber = (filter: ChatFilter, key: ChatFilterSort): number =>
  key === 'run'
    ? Date.parse(filter.createdAt)
    : Number(filter.matchCount);

function detailOf(filter: ChatFilter): string {
  const type = t(`dashboard.settings.chatFilters.types.${filter.filterType}`);
  const action = t(`dashboard.settings.chatFilters.actions.${filter.action}`);
  const hits = t('dashboard.settings.chatFilters.matches', { count: Number(filter.matchCount) });

  return `${type} · ${action} · ${hits}`;
}

const createOpen = ref(false);
const actionError = ref<string | undefined>(undefined);

function onError(failure: Error): void {
  actionError.value = errorText(failure, t);
}

function flip(filter: ChatFilter): void {
  actionError.value = undefined;
  toggle.mutate({ filter, isEnabled: !filter.isEnabled }, { onError });
}

function removeFilter(filter: ChatFilter, close: () => void): void {
  actionError.value = undefined;
  close();
  remove.mutate(filter, { onError });
}
</script>

<template>
  <SettingsPageFrame body="none" :crumb="$t('dashboard.settings.chatFilters.crumb')">
    <template v-if="can('moderation:filter:write')" #actions>
      <PageCreateButton
        data-new-filter
        :label="$t('dashboard.settings.chatFilters.new')"
        @create="createOpen = true"
      />
    </template>
    <template v-if="tablet" #bar>
      <ListSort v-bind="sort.control.value" />
    </template>
    <ResourceList
      data-view="chat-filters"
      words="dashboard.settings.chatFilters"
      pane-key="filter"
      :rows="rows"
      :state="state"
      :sort="sort"
      :sort-in-head="!tablet"
      :name-of="(filter) => filter.name"
      :detail-of="detailOf"
      :number-of="sortNumber"
      :action-error="actionError"
      :is-off="(filter) => !filter.isEnabled && can('moderation:filter:write')"
      :can-create="can('moderation:filter:write')"
      @create="createOpen = true"
      :error="filters.error.value"
      @retry="filters.refetch()"
    >
      <template #trailing="{ row }">
        <GatedSwitch
          action="moderation:filter:write"
          :model-value="row.isEnabled"
          :disabled="toggle.isPending.value"
          :aria-label="$t('dashboard.settings.chatFilters.toggle', { name: row.name })"
          @update:model-value="flip(row)"
        />
      </template>
      <template #editor="{ row, close }">
        <ChatFilterEditor :key="row.id" :filter="row" @remove="removeFilter(row, close)" />
      </template>
    </ResourceList>
  </SettingsPageFrame>
  <ChatFilterCreateDialog v-if="can('moderation:filter:write')" v-model:open="createOpen" />
</template>
