<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel's event types: a search box and one row per event. The open event is the `selected` type.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useEventResponses, useUpdateEventResponse, type EventResponse } from '@/api/eventResponses';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import ListPanel from '@/components/layout/ListPanel.vue';
import ListSort from '@/components/layout/ListSort.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Switch } from '@/components/ui/switch';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { recordSortValue, type ListSortWithControl, type RecordSortKey } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';

import { iconOf } from './eventResponseDraft';
import EventResponseTestButton from './EventResponseTestButton.vue';
import { useEventName } from './useEventName';

const props = defineProps<{
  selected: string | null;
  sort: ListSortWithControl<RecordSortKey>;
  // On a phone the page has no bar, so the sort sits in this list's head.
  sortInHead: boolean;
}>();
const emit = defineEmits<{ pick: [eventType: string] }>();

const { t } = useI18n();
const { can } = useCan();
const eventName = useEventName();
const { channelId } = useCurrentChannel();
const responses = useEventResponses(channelId);
const update = useUpdateEventResponse(channelId);

const search = ref('');

const state = usePanelState(responses, (data: EventResponse[]): boolean =>
  data.length === 0);

const rows = computed<EventResponse[]>(() => {
  const needle = search.value.trim().toLowerCase();

  const found = (responses.data.value ?? []).filter((row): boolean =>
    eventName(row.eventType).toLowerCase().includes(needle));

  // An event is named in words, so A to Z follows the words a person reads, not the key.
  return props.sort.sorted(found, (row, key) =>
    recordSortValue({ name: eventName(row.eventType), updatedAt: row.updatedAt }, key));
});

// Off is a word of the detail line, not a badge: beside the test button and the switch it squeezed the name.
function sourceOf(row: EventResponse): string {
  if (row.followsPlatformDefault)
    return t('dashboard.eventResponses.list.default');

  if (row.responseType === 'pipeline')
    return t('dashboard.eventResponses.list.actions');

  return t('dashboard.eventResponses.list.own');
}

function detailOf(row: EventResponse): string {
  const source = sourceOf(row);

  return row.isEnabled
    ? source
    : `${t('dashboard.eventResponses.list.off')} · ${source}`;
}

function toggle(row: EventResponse): void {
  update.mutate({ eventType: row.eventType, change: { isEnabled: !row.isEnabled } });
}
</script>

<template>
  <div class="flex min-h-0 flex-1 flex-col gap-3">
    <InlineNotice v-if="update.error.value" tone="error" compact data-action-error>
      {{ errorText(update.error.value, t) }}
    </InlineNotice>
    <ListPanel
      v-model="search"
      :title="$t('dashboard.eventResponses.list.title')"
      :placeholder="$t('dashboard.eventResponses.list.search')"
      :count="$t('dashboard.eventResponses.list.count', { count: rows.length })"
      :state="state"
      :empty-text="$t('dashboard.eventResponses.list.empty')"
      :error-text="$t('dashboard.eventResponses.list.error')"
      :error="responses.error.value"
      @retry="responses.refetch()"
    >
      <template v-if="sortInHead" #actions>
        <ListSort v-bind="sort.control.value" />
      </template>
      <p v-if="rows.length === 0" class="p-4 text-center text-sm text-muted-foreground">
        {{ $t('dashboard.eventResponses.list.noMatch') }}
      </p>
      <SummaryRow
        v-for="row in rows"
        v-else
        :key="row.eventType"
        pick
        :selected="row.eventType === selected"
        :title="eventName(row.eventType)"
        :detail="detailOf(row)"
        data-event-row
        :data-event-type="row.eventType"
        @click="emit('pick', row.eventType)"
      >
        <template #leading>
          <component :is="iconOf(row.eventType)" class="size-5" aria-hidden="true" />
        </template>
        <template v-if="can('eventresponses:write')" #trailing>
          <EventResponseTestButton compact :event-type="row.eventType" />
          <Switch
            :model-value="row.isEnabled"
            :aria-label="eventName(row.eventType)"
            @update:model-value="toggle(row)"
          />
        </template>
      </SummaryRow>
    </ListPanel>
  </div>
</template>
