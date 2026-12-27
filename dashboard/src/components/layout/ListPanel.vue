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
import EmptyState from '@/components/layout/EmptyState.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import SearchField from '@/components/layout/SearchField.vue';
import { Button } from '@/components/ui/button';
import type { PanelState } from '@/composables/usePanelState';

withDefaults(
  defineProps<{
    title: string;
    // Absent: the panel keeps its head without a search (a page that searches elsewhere or has no search).
    placeholder?: string;
    // The ready-made row count ("22 scripts"); it leads the description line, the same on every list, once the
    // list is ready (a loading list has no count yet).
    count?: string;
    description?: string;
    state?: PanelState;
    emptyText?: string;
    emptyKind?: InstanceType<typeof PanelCard>['$props']['emptyKind'];
    errorText?: string;
    // The failed load, for the reason the server gave (see PanelCard).
    error?: Error | null;
    // An empty list offers the first one to a person who may make it, as on Commands.
    canCreate?: boolean;
    // A phone list with no head: the page then puts its own search above the card.
    headless?: boolean;
  }>(),
  {
    placeholder: undefined,
    count: undefined,
    description: undefined,
    state: 'ready',
    emptyText: undefined,
    emptyKind: 'none',
    errorText: undefined,
    error: undefined,
    canCreate: false,
    headless: false,
  },
);

// enter: Enter pressed in the search (a page may open the first hit).
defineEmits<{
  retry: [];
  enter: [];
  create: [];
}>();

const search = defineModel<string>({ default: '' });
</script>

<template>
  <PanelCard
    :title="title"
    :description="[state === 'ready' ? count : undefined, description].filter(Boolean).join(' · ') || undefined"
    :state="state"
    :empty-text="emptyText"
    :empty-kind="emptyKind"
    :error-text="errorText"
    :error="error"
    :headless="headless"
    @retry="$emit('retry')"
  >
    <template #actions>
      <slot name="actions" />
      <!-- Concentric with the panel corner: 8px from the top and the right, so a 20 - 8 = 12px radius.
           A phone fills the controls row with it: beside a sort when both fit, else the whole row. It never gets
           narrower than its 9rem: alone in the row it shrank to 12 pixels beside the title. -->
      <SearchField
        v-if="placeholder !== undefined"
        v-model="search"
        class="w-52 rounded-xl max-md:w-auto max-md:min-w-36 max-md:flex-[1_1_9rem] md:-mr-2"
        :placeholder="placeholder"
        @keydown.enter="$emit('enter')"
      />
    </template>
    <slot />
    <template #empty>
      <slot name="empty">
        <EmptyState :kind="emptyKind" :description="emptyText ?? $t('common.panel.empty')">
          <template v-if="canCreate && emptyKind === 'none'" #action>
            <Button type="button"
                    size="sm"
                    variant="outline"
                    data-make-first
                    @click="$emit('create')"
            >
              {{ $t('common.makeFirst') }}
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
