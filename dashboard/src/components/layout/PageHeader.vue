<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The fixed page header (C2): a 64px title row, then an optional 48px control bar for the page's tabs,
// filters and page-wide controls (the chat page's Display and Viewer), never inside a card header.
// actions holds the one primary action; meta is quiet text beside it (for example "Updated 2 min ago").
// The frame's controls follow the page's actions, so the page has one header row.
// back is the page's way up: a route location, drawn once at the start of the row before the crumb and title
// (left in LTR, right in RTL), never in actions.
import { computed, inject, type Component, type VNode } from 'vue';
import { routeLocationKey, type RouteLocationRaw } from 'vue-router';

import { i18n } from '@/i18n';
import { crumbGroupOf, onSidebar } from '@/layouts/dashboard/navigation';

import BackLink from './BackLink.vue';
import BoardPanelToggles from './BoardPanelToggles.vue';
import { frameActionsKey } from './frameActions';

const props = defineProps<{
  title: string;
  // Only a page off the sidebar names its own crumb; a sidebar page shows its sidebar group.
  crumb?: string;
  back?: RouteLocationRaw;
  backLabel?: string;
  // The control bar holds list controls (filters, sort): a phone that shows only the open detail hides it.
  barHiddenOnPhone?: boolean;
}>();

// Typed slots: a page that fills a slot name this header does not have fails the type check.
defineSlots<{
  title?: () => VNode[];
  status?: () => VNode[];
  meta?: () => VNode[];
  actions?: () => VNode[];
  bar?: () => VNode[];
}>();

const frameActions: Component | null = inject(frameActionsKey, null);

const { t } = i18n.global;
const route = inject(routeLocationKey, null);
// On a sidebar page the sidebar group wins over a passed crumb, so a page can never name a different group.
const shownCrumb = computed<string | undefined>(() => {
  const name = String(route?.name ?? '');
  const group = crumbGroupOf(name);

  if (group !== undefined)
    return t(`frame.group.${group}`);

  return onSidebar(name)
    ? undefined
    : props.crumb;
});
</script>

<template>
  <!-- A narrow pane drops the quiet text first (meta, then the crumb); past that the actions wrap to their own full-width line, starting at the left.
       From @2xl they stand at the right, and wrap there until @4xl has the room for one row. A phone keeps them beside the title while they fit; past that they wrap, never past the screen edge. -->
  <header class="@container flex-none">
    <div
      class="flex min-h-16 flex-wrap items-center gap-x-3 gap-y-2 border-b border-border px-6 py-3 @4xl:flex-nowrap @4xl:py-0 max-md:min-h-12 max-md:gap-x-2 max-md:px-4 max-md:py-1.5"
    >
      <BackLink v-if="back" :to="back" :label="backLabel" class="-ms-2 flex-none" />
      <span
        v-if="shownCrumb"
        data-slot="page-crumb"
        class="hidden text-muted-foreground after:ml-3 after:opacity-50 after:content-['/'] @xl:inline"
      >
        {{ shownCrumb }}
      </span>
      <h1 class="min-w-0 truncate text-xl font-semibold tracking-tight"><slot name="title">{{ title }}</slot></h1>
      <slot name="status" />
      <div
        data-slot="page-actions"
        class="flex items-center gap-3"
        :class="
          $slots.actions
            ? 'w-full flex-wrap @2xl:ml-auto @2xl:w-auto @2xl:max-w-full @2xl:justify-end @4xl:shrink-0 @4xl:flex-nowrap max-md:ml-auto max-md:w-auto max-md:max-w-full max-md:justify-end max-md:gap-2'
            : 'ml-auto shrink-0 flex-nowrap max-md:gap-2'
        "
      >
        <span v-if="$slots.meta"
              class="hidden text-muted-foreground @4xl:inline"
        ><slot name="meta" /></span>
        <slot name="actions" />
        <BoardPanelToggles />
        <component :is="frameActions" v-if="frameActions" />
      </div>
    </div>
    <div
      v-if="$slots.bar"
      data-slot="page-bar"
      class="flex min-h-12 flex-wrap items-center gap-x-3 gap-y-1.5 border-b border-border px-6 py-1.5 max-md:min-h-10 max-md:px-4 max-md:py-1"
      :class="barHiddenOnPhone ? 'max-md:hidden' : ''"
    >
      <slot name="bar" />
    </div>
  </header>
  <!-- Why a header button is off, on a phone or tablet (OffReason moves its text here). -->
  <div
    data-slot="page-off-reasons"
    class="flex flex-none flex-col items-end px-6 text-end *:pt-2 max-md:px-4"
  />
</template>
