<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Custom event feeds: outside sources (a heart-rate sensor, a REST ticker, a companion app) whose data becomes a
// `custom.<name>` event. Each feed fires pipelines, fills {{custom.<name>.*}} variables and feeds overlays.
// The list follows the bot: a feed made, changed or fed from anywhere shows without a reload.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useDeleteEventFeed,
  useEventFeeds,
  useSaveEventFeed,
  type EventFeed,
} from '@/api/customEventFeeds';
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PageCreateButton from '@/components/layout/PageCreateButton.vue';
import ResourceList from '@/components/layout/ResourceList.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useScreenFrom } from '@/composables/useLayout';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';

import EventFeedCreateDialog from './components/EventFeedCreateDialog.vue';
import EventFeedEditor from './components/EventFeedEditor.vue';
import { feedDraft, feedForm, type FeedSort } from './eventFeedForm';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const feeds = useEventFeeds(channelId);
const save = useSaveEventFeed(channelId);
const remove = useDeleteEventFeed(channelId);

const state = usePanelState(feeds, (rows) =>
  rows.length === 0);

const rows = computed(() => feeds.data.value ?? []);

const tablet = useScreenFrom('tablet');
const sort = useListSortControl<FeedSort>('custom-event-feeds', () => [
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'received',
    label: t('dashboard.settings.customEventFeeds.sortReceived'),
    newestFirst: true,
  },
]);

function receivedAt(feed: EventFeed): number {
  return feed.lastReceivedAt
    ? Date.parse(feed.lastReceivedAt)
    : 0;
}

function detailOf(feed: EventFeed): string {
  const { kind } = feedForm(feed);

  return `custom.${feed.name} · ${t(`dashboard.settings.customEventFeeds.kind.${kind}`)}`;
}

const createOpen = ref(false);
const actionError = ref<string | undefined>(undefined);

function onError(failure: Error): void {
  actionError.value = errorText(failure, t);
}

// The switch saves the feed as it is with the other state. A saved secret stays: an empty secret keeps it.
function flip(feed: EventFeed): void {
  const draft = feedDraft(feedForm(feed), !feed.isEnabled);

  actionError.value = undefined;
  save.mutate({ id: feed.id, draft }, { onError });
}

function removeFeed(feed: EventFeed, close: () => void): void {
  actionError.value = undefined;
  close();
  remove.mutate(feed.id, { onError });
}
</script>

<template>
  <SettingsPageFrame body="none">
    <template v-if="can('customdata:write')" #actions>
      <PageCreateButton
        data-new-feed
        :label="$t('dashboard.settings.customEventFeeds.new')"
        @create="createOpen = true"
      />
    </template>
    <template v-if="tablet" #bar>
      <ListSort v-bind="sort.control.value" />
    </template>
    <ResourceList
      data-view="custom-event-feeds"
      words="dashboard.settings.customEventFeeds"
      pane-key="feed"
      :rows="rows"
      :state="state"
      :sort="sort"
      :sort-in-head="!tablet"
      :name-of="(feed) => feed.displayName"
      :tag-of="(feed) => feed.name"
      :detail-of="detailOf"
      :number-of="receivedAt"
      :action-error="actionError"
      :is-off="(feed) => !feed.isEnabled && can('customdata:write')"
      :can-create="can('customdata:write')"
      @create="createOpen = true"
      :error="feeds.error.value"
      @retry="feeds.refetch()"
    >
      <template #end="{ row }">
        <StatusBadge
          v-if="row.stoppedAt || row.lastError"
          data-feed-check-failed
          tone="bad"
          :label="$t(row.stoppedAt
            ? 'dashboard.settings.customEventFeeds.stopped'
            : 'dashboard.settings.customEventFeeds.checkFailed')"
        />
        <StatusBadge
          v-if="Object.keys(row.fieldErrors).length > 0"
          data-feed-failed
          tone="bad"
          :label="$t('dashboard.settings.customEventFeeds.failed')"
        />
      </template>
      <template #trailing="{ row }">
        <GatedSwitch
          action="customdata:write"
          data-feed-enabled
          :model-value="row.isEnabled"
          :disabled="save.isPending.value"
          :aria-label="$t('dashboard.settings.customEventFeeds.toggle', { name: row.displayName })"
          @update:model-value="flip(row)"
        />
      </template>
      <template #editor="{ row, close }">
        <EventFeedEditor :key="row.id" :feed="row" @remove="removeFeed(row, close)" />
      </template>
    </ResourceList>
  </SettingsPageFrame>
  <EventFeedCreateDialog v-if="can('customdata:write')" v-model:open="createOpen" />
</template>
