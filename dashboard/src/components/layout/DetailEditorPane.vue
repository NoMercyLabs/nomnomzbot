<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The detail column of a list/detail page. It owns the phone Back link, the idle panel (nothing picked), the
// missing panel (the picked row is gone) and the column's size. The domain editor stays on its page, in the
// default slot; ListDetail owns whether the column shows at all.
// Closing is the same on every page: the Back link, the cross in the editor's head (DetailClose) and Escape.
import { useEventListener } from '@vueuse/core';
import { computed, provide } from 'vue';
import { useRoute, type RouteLocationRaw } from 'vue-router';

import BackLink from '@/components/layout/BackLink.vue';
import { closeDetailKey } from '@/components/layout/detailPane';
import EmptyState from '@/components/layout/EmptyState.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import { withoutOpenPanes } from '@/composables/useQueryPane';
import { isTyping } from '@/composables/useShortcut';
import { injectUnsavedGuard, leaveWhenAllowed } from '@/composables/useUnsavedGuard';

const props = withDefaults(
  defineProps<{
    // A row is picked.
    open: boolean;
    // The picked row no longer exists.
    missing?: boolean;
    idleTitle: string;
    idleText: string;
    missingText?: string;
    backLabel: string;
  }>(),
  {
    missing: false,
    missingText: undefined,
  },
);

const emit = defineEmits<{ back: [] }>();

// Typed work in the editor makes every way back (Back, the cross, Escape) ask first.
const guard = injectUnsavedGuard();

function back(): Promise<void> {
  return leaveWhenAllowed(guard, () =>
    emit('back'));
}

function leave(): void {
  void back();
}

provide(closeDetailKey, leave);

const route = useRoute();
const listAddress = computed(() =>
  ({ query: withoutOpenPanes(route.query) }) as const satisfies RouteLocationRaw);

// What is open over the page takes the Escape first: a dialog, a menu, a list, or the code editor window.
const OVER_THE_PAGE = [
  '[data-dismissable-layer]:not([data-state="closed"])',
  '[role="menu"][data-state="open"]',
  '[role="listbox"][data-state="open"]',
  '[data-own-keys]',
].join(',');

useEventListener(document, 'keydown', (event) => {
  if (
    event.key !== 'Escape' ||
    event.defaultPrevented ||
    !props.open ||
    isTyping(event.target) ||
    document.querySelector(OVER_THE_PAGE) !== null
  ) return;

  void back();
});
</script>

<template>
  <PanelCard
    v-if="!open"
    state="empty"
    :title="idleTitle"
  >
    <template #empty>
      <EmptyState kind="none" :description="idleText" />
    </template>
  </PanelCard>
  <div v-else class="flex flex-1 flex-col gap-2 md:min-h-0">
    <BackLink
      data-detail-back
      data-page-inset
      class="self-start md:hidden"
      :to="listAddress"
      :label="backLabel"
      :leave="leave"
    />
    <slot name="header" />
    <PanelCard
      v-if="missing"
      state="empty"
      :title="idleTitle"
    >
      <template #empty>
        <EmptyState kind="noMatch" :description="missingText ?? idleText" />
      </template>
    </PanelCard>
    <slot v-else />
  </div>
</template>
