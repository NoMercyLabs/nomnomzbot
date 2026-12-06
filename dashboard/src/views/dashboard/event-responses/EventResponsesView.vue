<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Event responses page: the channel's event types on the left, the open event's reply on the right.
import { computed } from 'vue';

import { useEventResponses, type EventResponse } from '@/api/eventResponses';
import DetailEditorPane from '@/components/layout/DetailEditorPane.vue';
import ListDetail from '@/components/layout/ListDetail.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useScreenFrom } from '@/composables/useLayout';
import { useRecordSort } from '@/composables/useListSort';
import { useQueryPane } from '@/composables/useQueryPane';

import EventResponseEditor from './components/EventResponseEditor.vue';
import EventResponseList from './components/EventResponseList.vue';

const { channelId } = useCurrentChannel();
const { can } = useCan();
const responses = useEventResponses(channelId);
const tablet = useScreenFrom('tablet');
const sort = useRecordSort('event-responses', ['name', 'updated']);

// The open event lives in the address (?event=), so a refresh or a link keeps it.
const pane = useQueryPane('event');
const selected = pane.id;
const row = computed<EventResponse | undefined>(() =>
  (responses.data.value ?? []).find(
    (item): boolean => item.eventType === selected.value,
  ),
);

</script>

<template>
  <PageHeader
    :title="$t('dashboard.eventResponses.title')"
  >
    <template v-if="tablet" #bar>
      <!-- Like Commands: the sort leads the bar over the list; on a phone it sits in the list's own head. -->
      <ListSort v-bind="sort.control.value" />
    </template>
  </PageHeader>
  <ListDetail :show-detail="row !== undefined">
    <template #list>
      <EventResponseList
        :selected="selected"
        :sort="sort"
        :sort-in-head="!tablet"
        @pick="pane.open"
      />
    </template>
    <template v-if="can('eventresponses:write')" #detail>
      <DetailEditorPane
        :open="row !== undefined"
        :idle-title="$t('dashboard.eventResponses.list.pickTitle')"
        :idle-text="$t('dashboard.eventResponses.list.pick')"
        :back-label="$t('dashboard.eventResponses.back')"
        @back="pane.close"
      >
        <EventResponseEditor v-if="row" :key="row.eventType" :row="row" />
      </DetailEditorPane>
    </template>
  </ListDetail>
</template>
