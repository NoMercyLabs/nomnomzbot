<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->

<script setup lang="ts">
// The channel's numbered quotes, like every list: search on the left, the picked quote open beside it to edit or
// delete. Random opens a quote the server picks. The server reports every change on the "quotes" config domain,
// so the list follows chat commands and other dashboards live.
import { refDebounced } from '@vueuse/core';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { fetchRandomQuote, useDeleteQuote, useQuotes, type Quote, type QuoteSort } from '@/api/quotes';
import DetailEditorPane from '@/components/layout/DetailEditorPane.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import ListDetail from '@/components/layout/ListDetail.vue';
import ListPanel from '@/components/layout/ListPanel.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PageCreateButton from '@/components/layout/PageCreateButton.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import ShowMoreFooter from '@/components/layout/ShowMoreFooter.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useScreenFrom } from '@/composables/useLayout';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { useQueryPane } from '@/composables/useQueryPane';
import { errorText } from '@/lib/errors';
import Dices from '~icons/nnz/dices';

import QuoteDialog from './QuoteDialog.vue';
import QuoteEditor from './QuoteEditor.vue';
import QuoteRow from './QuoteRow.vue';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();

const search = ref('');
const typed = refDebounced(search, 300);

const tablet = useScreenFrom('tablet');
// The list comes in pages, so the server sorts it.
const sort = useListSortControl<QuoteSort>('quotes', () => [
  {
    value: 'created',
    label: t('listSort.keys.created'),
    newestFirst: true,
  },
  { value: 'name', label: t('listSort.keys.name') },
]);

const quotes = useQuotes(channelId, typed, () => ({
  key: sort.key.value,
  direction: sort.direction.value,
}));
const remove = useDeleteQuote(channelId);

const pages = computed(() => quotes.data.value?.pages ?? []);
const rows = computed(() =>
  pages.value.flatMap((page) => page.quotes));
const total = computed<number>(() => pages.value.at(-1)?.total ?? 0);
const listState = usePanelState(quotes, (data) =>
  data.pages[0]?.quotes.length === 0);

const creating = ref(false);
const actionError = ref<string | undefined>(undefined);

// A random pick may lie beyond the loaded page, so the pane also knows the quote it was handed.
const random = ref<Quote | null>(null);
const picking = ref(false);
const pane = useQueryPane('quote');
const open = computed<Quote | undefined>(() =>
  rows.value.find((item) => item.id === pane.id.value) ??
  (random.value?.id === pane.id.value
    ? random.value
    : undefined));

async function pickRandom(): Promise<void> {
  actionError.value = undefined;
  picking.value = true;

  try {
    random.value = await fetchRandomQuote();
    pane.open(random.value.id);
  } catch (failure) {
    actionError.value = errorText(failure, t);
  } finally {
    picking.value = false;
  }
}

function removeQuote(item: Quote): void {
  actionError.value = undefined;

  remove.mutate(Number(item.number), {
    onSuccess: (): void => pane.close(),
    onError: (failure: Error): void => {
      actionError.value = errorText(failure, t);
    },
  });
}

// The pane keeps the random quote itself, so a save has to reach it here.
function keepSaved(saved: Quote): void {
  if (random.value?.id === saved.id) {
    random.value = saved;
  }
}
</script>

<template>
  <PageHeader :title="t('dashboard.quotes.title')">
    <template #actions>
      <Button v-if="can('quotes:read')"
              type="button"
              variant="outline"
              size="sm"
              data-quote-random
              class="max-md:button-icon-only"
              :aria-label="t('dashboard.quotes.random')"
              :loading="picking"
              @click="pickRandom"
      >
        <Dices aria-hidden="true" />
        <!-- Below md the header has room for the icon only; the name stays for screen readers. -->
        <span>{{ t("dashboard.quotes.random") }}</span>
      </Button>
      <PageCreateButton
        v-if="can('quotes:write')"
        data-quote-new
        :label="t('dashboard.quotes.new')"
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
        data-quote-search
        :title="t('dashboard.quotes.listTitle')"
        :placeholder="t('dashboard.quotes.search')"
        :count="t('dashboard.quotes.count', { count: total })"
        :state="listState"
        :searched="typed"
        :empty-title="t('dashboard.quotes.emptyTitle')"
        :empty-text="t('dashboard.quotes.empty')"
        :create-label="t('dashboard.quotes.makeFirst')"
        :error-text="t('dashboard.quotes.error')"
        :can-create="can('quotes:write')"
        @create="creating = true"
        :error="quotes.error.value"
        @retry="quotes.refetch()"
      >
        <template v-if="!tablet" #actions>
          <ListSort v-bind="sort.control.value" />
        </template>
        <QuoteRow
          v-for="item in rows"
          :key="item.id"
          :quote="item"
          :selected="item.id === pane.id.value"
          data-quote-row
          @click="pane.open(item.id)"
        />
        <template v-if="quotes.hasNextPage.value" #footer>
          <ShowMoreFooter data-quote-more
                          :remaining="total - rows.length"
                          @more="quotes.fetchNextPage()"
          />
        </template>
      </ListPanel>
    </template>
    <template #detail>
      <DetailEditorPane
        :open="open !== undefined"
        :idle-title="t('dashboard.quotes.pickTitle')"
        :idle-text="t('dashboard.quotes.pick')"
        :back-label="t('common.back')"
        @back="pane.close()"
      >
        <QuoteEditor v-if="open"
                     :key="open.id"
                     :quote="open"
                     @remove="removeQuote"
                     @saved="keepSaved"
        />
      </DetailEditorPane>
    </template>
  </ListDetail>
  <QuoteDialog v-model:open="creating" />
</template>
