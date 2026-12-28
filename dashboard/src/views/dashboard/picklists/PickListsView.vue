<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->

<script setup lang="ts">
// The channel's named pick lists, the lists behind {list.pick.<name>} in a reply. Like every list: search on the
// left, the picked list open beside it to edit (rename included) or delete.
import { refDebounced } from '@vueuse/core';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useDeletePickList, usePickLists, type PickList, type PickListSort } from '@/api/pickLists';
import DetailEditorPane from '@/components/layout/DetailEditorPane.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import ListDetail from '@/components/layout/ListDetail.vue';
import ListPanel from '@/components/layout/ListPanel.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PageCreateButton from '@/components/layout/PageCreateButton.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import ShowMoreFooter from '@/components/layout/ShowMoreFooter.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useScreenFrom } from '@/composables/useLayout';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { useQueryPane } from '@/composables/useQueryPane';
import { errorText } from '@/lib/errors';

import PickListDialog from './PickListDialog.vue';
import PickListEditor from './PickListEditor.vue';
import PickListRow from './PickListRow.vue';

const pageSize = 50;

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();

const search = ref('');
const typed = refDebounced(search, 300);
const limit = ref(pageSize);

const tablet = useScreenFrom('tablet');
// The list comes in pages, so the server sorts it.
const sort = useListSortControl<PickListSort>('picklists', () => [
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'updated',
    label: t('listSort.keys.updated'),
    newestFirst: true,
  },
  {
    value: 'created',
    label: t('listSort.keys.created'),
    newestFirst: true,
  },
]);

const lists = usePickLists(channelId, typed, limit, () => ({
  key: sort.key.value,
  direction: sort.direction.value,
}));
const remove = useDeletePickList(channelId);

const rows = computed(() => lists.data.value?.lists ?? []);
const total = computed<number>(() => lists.data.value?.total ?? 0);
const hasMore = computed(() => lists.data.value?.hasMore === true);
const listState = usePanelState(lists, (page) =>
  page.lists.length === 0);

const creating = ref(false);
const actionError = ref<string | undefined>(undefined);

const pane = useQueryPane('list');
const open = computed<PickList | undefined>(() =>
  rows.value.find((item) => item.id === pane.id.value));

function removeList(item: PickList): void {
  actionError.value = undefined;

  remove.mutate(item.id, {
    onSuccess: (): void => pane.close(),
    onError: (failure: Error): void => {
      actionError.value = errorText(failure, t);
    },
  });
}

function loadMore(): void {
  limit.value += pageSize;
}
</script>

<template>
  <PageHeader :title="t('dashboard.picklists.title')">
    <template #actions>
      <PageCreateButton
        v-if="can('picklists:write')"
        data-picklist-new
        :label="t('dashboard.picklists.new')"
        @create="creating = true"
      />
    </template>
    <template v-if="tablet" #bar>
      <ListSort v-bind="sort.control.value" />
    </template>
  </PageHeader>
  <ListDetail :show-detail="open !== undefined">
    <template #list>
      <InlineNotice v-if="actionError" class="mb-3" tone="error" compact>{{ actionError }}</InlineNotice>
      <ListPanel
        v-model="search"
        data-picklist-search
        :title="t('dashboard.picklists.listTitle')"
        :placeholder="t('dashboard.picklists.search')"
        :count="t('dashboard.picklists.count', { count: total })"
        :state="listState"
        :searched="typed"
        :empty-title="t('dashboard.picklists.emptyTitle')"
        :empty-text="t('dashboard.picklists.empty')"
        :create-label="t('dashboard.picklists.makeFirst')"
        :error-text="t('dashboard.picklists.error')"
        :can-create="can('picklists:write')"
        @create="creating = true"
        :error="lists.error.value"
        @retry="lists.refetch()"
      >
        <template v-if="!tablet" #actions>
          <ListSort v-bind="sort.control.value" />
        </template>
        <PickListRow
          v-for="item in rows"
          :key="item.id"
          :list="item"
          :selected="item.id === pane.id.value"
          data-picklist-row
          @click="pane.open(item.id)"
        />
        <template v-if="hasMore" #footer>
          <ShowMoreFooter data-picklist-more :remaining="total - rows.length" @more="loadMore" />
        </template>
      </ListPanel>
    </template>
    <template #detail>
      <DetailEditorPane
        :open="open !== undefined"
        :idle-title="t('dashboard.picklists.pickTitle')"
        :idle-text="t('dashboard.picklists.pick')"
        :back-label="t('common.back')"
        @back="pane.close()"
      >
        <PickListEditor v-if="open" :key="open.id" :list="open" @remove="removeList" />
      </DetailEditorPane>
    </template>
  </ListDetail>
  <PickListDialog v-model:open="creating" />
</template>
