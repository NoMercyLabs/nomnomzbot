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
// Balance: the first ink sits one --row-pad-x from the row edge on both sides. A trailing button sits
// outside the body, so its wrapper adds the same. A ghost icon button has no edge, so its ink
// starts one padding inside it: it gets a negative margin equal to that padding (8px).
import { computed, useSlots } from 'vue';
import ChevronRight from '~icons/nnz/chevron-right';

import TypedLines from './TypedLines.vue';

defineOptions({ inheritAttrs: false });

const props = withDefaults(
  defineProps<{
    title: string;
    detail?: string;
    // A third, smaller line for who or when, under the detail.
    meta?: string;
    pick?: boolean;
    // The main choice of a short list of picks: the row wears the fill of a main button.
    main?: boolean;
    // A row that opens something else ends with a chevron.
    chevron?: boolean;
    selected?: boolean;
    // A row in a crowded panel: the text keeps a minimum width and cuts with an ellipsis instead of wrapping.
    truncate?: boolean;
    // A list whose row opens beside it: from md up a long name or detail stops after two lines. A phone shows it all.
    clamp?: boolean;
    // A row that ends in something small (a time, one icon): the end stays beside the text, which wraps instead.
    smallEnd?: boolean;
    // A row whose trailing controls always sit under the text on a phone.
    stack?: boolean;
  }>(),
  {
    detail: undefined,
    meta: undefined,
    pick: false,
    main: false,
    chevron: false,
    selected: false,
    truncate: false,
    clamp: false,
    smallEnd: false,
    stack: false,
  },
);

const slots = useSlots();

const textClass = computed<string>(() =>
  props.truncate
    ? 'min-w-24'
    : '');
// The room the text keeps before the buttons drop under it: as wide as the text itself, with a limit. A fixed
// width dropped the buttons under a title as short as "Kick" while the row was half empty (owner 2026-12-07).
// A row that cuts its text, or ends in something small, has a lower limit (owner 2026-12-06, the Overlays list).
const limitClass = computed<string>(() =>
  props.truncate || props.smallEnd
    ? 'max-w-24'
    : 'max-w-40');
// A slot can hold more than the title and detail say, so such a row keeps the whole room.
const roomClass = computed<string>(() =>
  slots.title || slots.meta || slots['detail-lead']
    ? `${limitClass.value} w-40`
    : limitClass.value);
const secondLine = computed<string>(() => {
  const { detail = '', meta = '' } = props;

  return detail.length >= meta.length
    ? detail
    : meta;
});
const clampClass = computed<string>(() =>
  props.clamp
    ? 'md:line-clamp-2'
    : '');
const titleClass = computed<string>(() =>
  props.truncate
    ? 'truncate'
    : `wrap-break-word text-balance ${clampClass.value}`);
// Balanced lines: a wrapped sentence never ends with one or two words alone on a line. Typed line breaks stay.
const detailClass = computed<string>(() =>
  props.truncate
    ? 'truncate'
    : `min-w-0 wrap-break-word whitespace-pre-line text-balance ${clampClass.value}`);
// Under 640px a stacked row puts its controls close under the text.
const stackBodyClass = computed<string>(() =>
  props.stack
    ? 'max-sm:min-h-0 max-sm:basis-full max-sm:pb-0'
    : '');
const stackTrailingClass = computed<string>(() =>
  props.stack
    ? 'max-sm:mt-0 max-sm:mb-2'
    : '');

// A picked row keeps its on/off switch beside the text at every width, so the switches of a list form one column
// (owner 2026-12-07, the Scripts list: some switches had dropped to a second line).
const wrapClass = computed<string>(() =>
  props.pick
    ? 'flex-wrap has-[>[data-slot=summary-row-trailing]>[data-slot=switch]]:flex-nowrap'
    : 'flex-wrap');

// The fill of a row that is a button parts it from the row above, so it drops the divider of the group and keeps a gap.
const filledRowClass = computed<string>(() =>
  props.pick
    ? 'border-transparent! py-0.5'
    : '');

const bodyClass = computed<string>(() => {
  if (props.selected)
    return 'bg-accent text-accent-foreground';

  if (props.main)
    return 'cursor-pointer bg-linear-to-b from-(--kit-pill-from) to-(--kit-pill-to) text-(--kit-ink) ring-1 ring-black/20 ring-inset hover:opacity-90 disabled:pointer-events-none disabled:opacity-65';

  return props.pick
    ? 'pressable-row cursor-pointer disabled:pointer-events-none disabled:opacity-65'
    : '';
});
// The muted gray is for the page's own surface; on the light fill of a main row it would be too faint to read.
const quietTextClass = computed<string>(() =>
  props.main
    ? 'text-(--kit-ink)/80'
    : 'text-muted-foreground');
</script>

<template>
  <!-- The trailing buttons drop to a second line, at the end, before the text gets squeezed: two buttons beside a
       title wrapped it one word per line (Home's Quick actions, reported four times by 2026-12-06). -->
  <div class="flex items-center gap-x-3 gap-y-1" :class="[wrapClass, filledRowClass]">
    <component
      :is="pick ? 'button' : 'div'"
      :type="pick ? 'button' : undefined"
      data-slot="summary-row-body"
      class="flex min-h-(--row-h) min-w-0 flex-auto items-center gap-3 rounded-(--row-radius) px-(--row-pad-x) py-(--row-pad-y) text-left [&>[data-variant=ghost][data-size^=icon]:first-child]:-ml-2 [&>[data-variant=ghost][data-size^=icon]:last-child]:-mr-2"
      :class="[bodyClass, stackBodyClass]"
      v-bind="$attrs"
    >
      <slot name="leading" />
      <span data-slot="summary-row-text" class="min-w-0 flex-1" :class="textClass">
        <!-- Wrap, never cut: on a phone a cut detail loses its meaning, and a long bot address its end.
             A row that sets truncate cuts instead, and keeps a minimum width. w-0 min-w-full: the text fills the
             room it gets and never asks for more. -->
        <span data-slot="summary-row-title"
              class="block w-0 min-w-full text-sm font-medium"
              :class="titleClass"
        ><slot name="title">{{ title }}</slot></span>
        <span v-if="detail" class="flex w-0 min-w-full items-center gap-2 text-sm" :class="quietTextClass">
          <slot name="detail-lead" />
          <span :class="detailClass"><TypedLines :text="detail" /></span>
        </span>
        <span
          v-if="meta || $slots.meta"
          data-slot="summary-row-meta"
          class="block w-0 min-w-full text-xs text-balance"
          :class="quietTextClass"
        ><slot name="meta">{{ meta }}</slot></span>
        <!-- Invisible and without height: it only measures the text, so the row knows the room to keep. -->
        <i
          aria-hidden="true"
          data-slot="summary-row-room"
          class="invisible block h-0 overflow-hidden text-sm font-medium whitespace-nowrap not-italic before:block before:content-[attr(data-first)] after:block after:content-[attr(data-second)]"
          :class="roomClass"
          :data-first="title"
          :data-second="secondLine"
        />
      </span>
      <slot name="end" />
      <ChevronRight
        v-if="chevron"
        data-slot="summary-row-chevron"
        class="size-4 flex-none"
        :class="quietTextClass"
        aria-hidden="true"
      />
    </component>
    <!-- More controls than one row holds (a guest's switches, volume and buttons on a phone) wrap inside the row,
         never past its edge. A list that passes the slot on without controls keeps no room for them. -->
    <div
      v-if="$slots.trailing"
      data-slot="summary-row-trailing"
      class="my-1.5 ml-auto flex empty:hidden max-w-full shrink-0 flex-wrap items-center justify-end gap-2 pr-(--row-pad-x) [&>[data-variant=ghost][data-size^=icon]:last-child]:-mr-2"
      :class="stackTrailingClass"
    >
      <slot name="trailing" />
    </div>
  </div>
</template>
