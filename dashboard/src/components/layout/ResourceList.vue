<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts" generic="Row extends { id: string }, Key extends string">
// A list page laid out like Commands (Stoney 2026-12-06: "i asked for 1 uniform ui"): the rows on the left, each
// with its switch, and the picked row open in an editor beside them. The open row is in the address (?jar=), so a
// link opens it. A page brings its rows, its words and its editor; the layout, search and sort live here.
import { computed } from 'vue';

import DetailEditorPane from '@/components/layout/DetailEditorPane.vue';
import EmptyState from '@/components/layout/EmptyState.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import ListDetail from '@/components/layout/ListDetail.vue';
import ListPanel from '@/components/layout/ListPanel.vue';
import ListSort from '@/components/layout/ListSort.vue';
import ShowMoreFooter from '@/components/layout/ShowMoreFooter.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import type { ListSortWithControl } from '@/composables/useListSort';
import type { PanelState } from '@/composables/usePanelState';
import { useQueryPane } from '@/composables/useQueryPane';
import { useShowMore } from '@/composables/useShowMore';

const props = defineProps<{
  // The block of words of this list (dashboard.economy.jars): title, search, count, empty, error, noMatch,
  // pickTitle and pick.
  words: string;
  // Names the open row in the address, and the rows for a test (data-jar-row).
  paneKey: string;
  rows: readonly Row[];
  state: PanelState;
  sort: ListSortWithControl<Key>;
  // On a phone the page has no sort in its bar, so it sits in this list's head.
  sortInHead: boolean;
  nameOf: (row: Row) => string;
  detailOf: (row: Row) => string;
  // A name that stays the same in every language; the shown name when absent.
  tagOf?: (row: Row) => string;
  // The value of a sort key other than the name. Absent: the server already searched and sorted the rows.
  numberOf?: (row: Row, key: Key) => number;
  // A row that is switched off says "Off" beside its switch, as on Commands.
  isOff?: (row: Row) => boolean;
  // Why a change made from a row (its switch, its delete) was refused.
  actionError?: string;
  // Why the list could not load, when the page knows more than the error of its words.
  loadError?: string;
  // The failed load, for the reason the server gave (see PanelCard).
  error?: Error | null;
  // The person may make a row, so the empty list offers the first one.
  canCreate?: boolean;
}>();

defineEmits<{ retry: []; create: [] }>();

defineSlots<{
  // What waits for an answer, above the list (an invite).
  above?: () => void;
  // The picture of a row that has one.
  leading?: (scope: { row: Row }) => void;
  end?: (scope: { row: Row }) => void;
  trailing?: (scope: { row: Row }) => void;
  editor: (scope: { row: Row; close: () => void }) => void;
  // Shown once every loaded row is on screen: the button of a page that loads the next rows from the server.
  footer?: () => void;
}>();

const search = defineModel<string>('search', { default: '' });

const found = computed<readonly Row[]>(() => {
  const { numberOf, nameOf } = props;

  if (numberOf === undefined)
    return props.rows;

  const needle = search.value.trim().toLowerCase();
  const matching = props.rows.filter((row) => nameOf(row).toLowerCase().includes(needle));

  return props.sort.sorted(matching, (row, key) =>
    key === 'name'
      ? nameOf(row)
      : numberOf(row, key));
});
const shown = useShowMore(() => found.value);

const pane = useQueryPane(props.paneKey);
const open = computed<Row | undefined>(() => props.rows.find((row) => row.id === pane.id.value));

function marks(row: Row): Record<string, string> {
  return {
    [`data-${props.paneKey}-row`]: '',
    [`data-${props.paneKey}-name`]: (props.tagOf ?? props.nameOf)(row),
  };
}

// A search that finds nothing is not an empty list, so it keeps the search field and says so.
const listState = computed<PanelState>(() =>
  props.state === 'empty' && search.value.trim() !== ''
    ? 'ready'
    : props.state);
</script>

<template>
  <ListDetail :show-detail="open !== undefined">
    <template #list>
      <slot name="above" />
      <InlineNotice v-if="actionError" class="mb-3" tone="error" compact>{{ actionError }}</InlineNotice>
      <ListPanel
        v-model="search"
        :title="$t(`${words}.title`)"
        :placeholder="$t(`${words}.search`)"
        :count="$t(`${words}.count`, { count: found.length })"
        :state="listState"
        :empty-text="$t(`${words}.empty`)"
        :error-text="loadError ?? $t(`${words}.error`)"
        :error="error"
        :can-create="canCreate"
        @retry="$emit('retry')"
        @create="$emit('create')"
      >
        <template v-if="sortInHead" #actions>
          <ListSort v-bind="sort.control.value" />
        </template>
        <EmptyState
          v-if="found.length === 0"
          kind="noMatch"
          :description="$t(`${words}.noMatch`)"
        />
        <SummaryRow
          v-for="row in shown.visible.value"
          v-else
          :key="row.id"
          pick
          :selected="row.id === pane.id.value"
          :title="nameOf(row)"
          :detail="detailOf(row)"
          clamp
          v-bind="marks(row)"
          @click="pane.open(row.id)"
        >
          <template #leading>
            <slot name="leading" :row="row" />
          </template>
          <template #end>
            <slot name="end" :row="row" />
            <!-- A phone shows the state by the switch alone, the same on every row: a word on the off rows only
                 squeezed their text. -->
            <StatusBadge v-if="isOff?.(row)"
                         class="max-md:hidden"
                         tone="off"
                         :label="$t('common.state.off')"
            />
          </template>
          <template #trailing>
            <slot name="trailing" :row="row" />
          </template>
        </SummaryRow>
        <template v-if="shown.hasMore.value || $slots.footer" #footer>
          <ShowMoreFooter
            v-if="shown.hasMore.value"
            :remaining="shown.remaining.value"
            @more="shown.more()"
          />
          <slot v-else name="footer" />
        </template>
      </ListPanel>
    </template>
    <template #detail>
      <DetailEditorPane
        :open="open !== undefined"
        :idle-title="$t(`${words}.pickTitle`)"
        :idle-text="$t(`${words}.pick`)"
        :back-label="$t('common.back')"
        @back="pane.close()"
      >
        <slot v-if="open" name="editor" :row="open" :close="pane.close" />
      </DetailEditorPane>
    </template>
  </ListDetail>
</template>
