<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One item of a RowGroup (V13, V21): a 14 medium title over a 14 muted detail line.
// pick: the whole row is the control (a button; pass role="radio" for a single choice).
// Rows that carry their own button stay plain and do not hover.
// Balance: the first ink sits 12px (px-3) from the row edge on both sides. A trailing button sits
// outside the body, so its wrapper adds pr-3. A ghost button has no border, so its ink starts
// one padding inside it: it gets a negative margin equal to that padding (10px, 8px for icons).
import { computed } from 'vue';
import ChevronRight from '~icons/nnz/chevron-right';

defineOptions({ inheritAttrs: false });

const props = withDefaults(
  defineProps<{
    title: string;
    detail?: string;
    // A third, smaller line for who or when, under the detail.
    meta?: string;
    pick?: boolean;
    // A row that opens something else ends with a chevron.
    chevron?: boolean;
    selected?: boolean;
    // A row in a crowded panel: the text keeps a minimum width and cuts with an ellipsis instead of wrapping.
    truncate?: boolean;
    // A list whose row opens beside it: from md up a long name or detail stops after two lines. A phone shows it all.
    clamp?: boolean;
  }>(),
  {
    detail: undefined,
    meta: undefined,
    pick: false,
    chevron: false,
    selected: false,
    truncate: false,
    clamp: false,
  },
);

const textClass = computed<string>(() =>
  props.truncate
    ? 'min-w-24'
    : '');
// The width the body keeps before the buttons drop under it. A row that cuts its text with an ellipsis does not
// squeeze it, so its buttons stay beside the text far longer (owner 2026-12-06, the Overlays list: every button
// had dropped under its overlay's name).
const basisClass = computed<string>(() =>
  props.truncate
    ? 'flex-[1_1_8rem]'
    : 'flex-[1_1_14rem]');
const clampClass = computed<string>(() =>
  props.clamp
    ? 'md:line-clamp-2'
    : '');
const titleClass = computed<string>(() =>
  props.truncate
    ? 'truncate'
    : `wrap-break-word ${clampClass.value}`);
const detailClass = computed<string>(() =>
  props.truncate
    ? 'truncate'
    : clampClass.value);

const bodyClass = computed<string>(() => {
  if (props.selected)
    return 'bg-accent text-accent-foreground';

  return props.pick
    ? 'cursor-pointer hover:bg-foreground/5'
    : '';
});
</script>

<template>
  <!-- The trailing buttons drop to a second line, at the end, before the body gets narrower than 14rem: two buttons
       beside a title wrapped it one word per line (Home's Quick actions, reported four times by 2026-12-06). -->
  <div class="flex flex-wrap items-center gap-x-3 gap-y-1">
    <component
      :is="pick ? 'button' : 'div'"
      :type="pick ? 'button' : undefined"
      data-slot="summary-row-body"
      class="flex min-h-11 min-w-0 items-center gap-3 rounded-lg px-3 py-2 text-left [&>[data-variant=ghost]:first-child]:-ml-2.5 [&>[data-variant=ghost]:last-child]:-mr-2.5 [&>[data-variant=ghost][data-size^=icon]:first-child]:-ml-2 [&>[data-variant=ghost][data-size^=icon]:last-child]:-mr-2"
      :class="[basisClass, bodyClass]"
      v-bind="$attrs"
    >
      <slot name="leading" />
      <span data-slot="summary-row-text" class="min-w-0 flex-1" :class="textClass">
        <!-- Wrap, never cut: on a phone a cut detail loses its meaning, and a long bot address its end.
             A row that sets truncate cuts instead, and keeps a minimum width. -->
        <span data-slot="summary-row-title"
              class="block text-sm font-medium"
              :class="titleClass"
        ><slot name="title">{{ title }}</slot></span>
        <span v-if="detail" class="flex items-center gap-2 text-sm text-muted-foreground">
          <slot name="detail-lead" />
          <span :class="detailClass">{{ detail }}</span>
        </span>
        <span
          v-if="meta || $slots.meta"
          data-slot="summary-row-meta"
          class="block text-xs text-muted-foreground"
        ><slot name="meta">{{ meta }}</slot></span>
      </span>
      <slot name="end" />
      <ChevronRight
        v-if="chevron"
        data-slot="summary-row-chevron"
        class="size-4 flex-none text-muted-foreground"
        aria-hidden="true"
      />
    </component>
    <div
      v-if="$slots.trailing"
      data-slot="summary-row-trailing"
      class="ml-auto flex shrink-0 items-center gap-2 pr-3 [&>[data-variant=ghost]:last-child]:-mr-2.5 [&>[data-variant=ghost][data-size^=icon]:last-child]:-mr-2"
    >
      <slot name="trailing" />
    </div>
  </div>
</template>
