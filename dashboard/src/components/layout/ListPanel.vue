<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The panel of a list page: a PanelCard whose head carries the list's search, in the same spot on every page
// (owner 2026-10-26: "the search baked into the list header like pipeline and overlay"). Extra head actions
// (a sort, a filter) go in the actions slot and sit left of the search, so the search keeps the right edge.
// An empty list with a search in it is always "no results for that search" with a way to clear it; the page only
// says that its list is empty.
import { computed, useTemplateRef } from 'vue';

import EmptyState from '@/components/layout/EmptyState.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import SearchField from '@/components/layout/SearchField.vue';
import { Button } from '@/components/ui/button';
import type { PanelState } from '@/composables/usePanelState';

const props = withDefaults(
  defineProps<{
    title: string;
    // Absent: the panel keeps its head without a search (a page that searches elsewhere or has no search).
    placeholder?: string;
    // The ready-made row count ("22 scripts"); it leads the description line, the same on every list, once the
    // list is ready (a loading list has no count yet).
    count?: string;
    description?: string;
    state?: PanelState;
    // How many rows the search and the filter leave: a loaded list with 0 of them shows its empty state. A page
    // whose state already says so leaves it out.
    rowCount?: number;
    // The search the shown rows answer, for a page that waits until the typing stops. Absent: the text in the box.
    searched?: string;
    // The headline of a list with nothing in it, and the sentence under it.
    emptyTitle?: string;
    emptyText?: string;
    emptyKind?: InstanceType<typeof PanelCard>['$props']['emptyKind'];
    errorText?: string;
    // The failed load, for the reason the server gave (see PanelCard).
    error?: Error | null;
    // An empty list offers the first one to a person who may make it, as on Commands.
    canCreate?: boolean;
    // What that button says ("Make the first timer").
    createLabel?: string;
    // The page can take its filter away (see clearFilters), so a filter that hides every row offers it.
    canClearFilters?: boolean;
    // A phone list with no head: the page then puts its own search above the card.
    headless?: boolean;
  }>(),
  {
    placeholder: undefined,
    count: undefined,
    description: undefined,
    state: 'ready',
    rowCount: undefined,
    searched: undefined,
    emptyTitle: undefined,
    emptyText: undefined,
    emptyKind: 'none',
    errorText: undefined,
    error: undefined,
    canCreate: false,
    createLabel: undefined,
    canClearFilters: false,
    headless: false,
  },
);

// enter: Enter pressed in the search (a page may open the first hit).
defineEmits<{
  retry: [];
  enter: [];
  create: [];
  clearFilters: [];
}>();

const search = defineModel<string>({ default: '' });
const field = useTemplateRef<InstanceType<typeof SearchField>>('field');
const query = computed<string>(() => (props.searched ?? search.value).trim());
const shownState = computed<PanelState>(() =>
  props.state === 'ready' && props.rowCount === 0
    ? 'empty'
    : props.state);

// The button leaves with the empty state, so the keyboard goes to the search box instead of the top of the page.
function clearSearch(): void {
  search.value = '';
  field.value?.focus();
}
</script>

<template>
  <PanelCard
    :title="title"
    :description="[shownState === 'ready' ? count : undefined, description].filter(Boolean).join(' · ') || undefined"
    :state="shownState"
    :empty-text="emptyText"
    :empty-kind="emptyKind"
    :error-text="errorText"
    :error="error"
    :headless="headless"
    skeleton="list"
    :skeleton-count="6"
    @retry="$emit('retry')"
  >
    <template #actions>
      <slot name="actions" />
      <!-- Concentric with the panel corner: 8px from the top and the right, so a 20 - 8 = 12px radius.
           A phone fills the controls row with it: beside a sort when both fit, else the whole row. It never gets
           narrower than its 9rem: alone in the row it shrank to 12 pixels beside the title. -->
      <SearchField
        v-if="placeholder !== undefined"
        ref="field"
        v-model="search"
        class="w-52 rounded-xl max-md:w-auto max-md:min-w-36 max-md:flex-[1_1_9rem] md:-mr-2"
        :placeholder="placeholder"
        @keydown.enter="$emit('enter')"
      />
    </template>
    <slot />
    <template #empty>
      <EmptyState
        v-if="query !== ''"
        kind="noMatch"
        :query="query"
        clearable
        @clear="clearSearch"
      >
        <template v-if="$slots.noMatchAction" #action>
          <slot name="noMatchAction" />
        </template>
      </EmptyState>
      <slot v-else name="empty">
        <EmptyState
          :kind="emptyKind"
          :title="emptyTitle"
          :description="emptyText ?? $t('common.panel.empty')"
          :clearable="canClearFilters && emptyKind === 'filtered'"
          @clear="$emit('clearFilters')"
        >
          <template v-if="canCreate && emptyKind === 'none'" #action>
            <Button type="button"
                    size="sm"
                    variant="outline"
                    data-make-first
                    @click="$emit('create')"
            >
              {{ createLabel ?? $t('common.makeFirst') }}
            </Button>
          </template>
        </EmptyState>
      </slot>
    </template>
    <template v-if="$slots.footer" #footer>
      <slot name="footer" />
    </template>
  </PanelCard>
</template>
