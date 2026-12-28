<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The mockup panel (V13, V21): a card with a head, a body and an optional foot, split by 1px dividers.
// tier: lead = the one panel the page is for; quiet = status the eye may skip, so its title is muted.
// state (C7): the panel keeps its size in every state. A skeleton in the shape of the content holds the place, and
// shows only when the wait is long (see useDelayedBusy). The default slot shows only in the ready state.
import { Comment, Fragment, computed, useSlots, type VNode } from 'vue';

import Cross from '~icons/nnz/cross';

import EmptyState from '@/components/layout/EmptyState.vue';
import ErrorId from '@/components/layout/ErrorId.vue';
import PanelSkeleton, { type SkeletonShape } from '@/components/layout/PanelSkeleton.vue';
import { Button } from '@/components/ui/button';
import { useDelayedBusy } from '@/composables/useDelayedBusy';
import { useDrawerClose } from '@/composables/useDrawerClose';
import type { PanelState } from '@/composables/usePanelState';
import { reasonText } from '@/lib/errors';

const props = withDefaults(
  defineProps<{
    title: string;
    description?: string;
    // The title is an h2; a page whose task is this one card (sign in, an invite) makes it the page's h1.
    heading?: 'h1' | 'h2';
    tier?: 'lead' | 'default' | 'quiet';
    pad?: boolean;
    // Inside a sheet or dialog the surface already frames it, so the card drops its own border.
    flush?: boolean;
    // One section in a flat list (a profile tab): a small heading over the content, no box, padding or dividers.
    bare?: boolean;
    // No head at all: the panel is only its body (a docked chat that needs every pixel for the feed).
    headless?: boolean;
    // The body never scrolls: its content (a virtual list) owns the one scroller, so there is no scroll in a scroll.
    still?: boolean;
    // A title a person typed (a trigger's words, a name) can be very long: it stays on one line and is cut, so the
    // actions keep their place at the right.
    cutTitle?: boolean;
    // On a phone the actions come after the description, as a row's action comes after its text.
    actionsLastOnPhone?: boolean;
    // The head of a list on a phone: the count and the sort share one row, and the search has the whole row under
    // it. untitled: the page's own header already names the list, so the title is for a screen reader only.
    phoneListHead?: 'titled' | 'untitled';
    state?: PanelState;
    // What the panel is loading: rows, a chart or stat tiles, and how many of them.
    skeleton?: SkeletonShape;
    skeletonCount?: number;
    // The rows on screen are being asked again: they stay in place and dim while that takes long.
    refreshing?: boolean;
    // The headline of the empty state (a few words); emptyText is the sentence under it.
    emptyTitle?: string;
    emptyText?: string;
    // Why nothing shows: a search found nothing (noMatch), a filter hides every row (filtered), the person may not
    // see it (gated), a queue is worked off (done).
    emptyKind?: InstanceType<typeof EmptyState>['$props']['kind'];
    errorText?: string;
    // The failed load behind state="error": the cause, what to do and the error ID show under the error text.
    error?: Error | null;
    // The page can take its filter away, so a filter that hides everything offers it (emptyKind filtered).
    canClearFilters?: boolean;
  }>(),
  {
    description: undefined,
    heading: 'h2',
    tier: 'default',
    pad: false,
    flush: false,
    bare: false,
    headless: false,
    still: false,
    cutTitle: false,
    actionsLastOnPhone: false,
    phoneListHead: undefined,
    state: 'ready',
    skeleton: 'list',
    skeletonCount: 3,
    refreshing: false,
    emptyTitle: undefined,
    emptyText: undefined,
    emptyKind: 'none',
    errorText: undefined,
    error: undefined,
    canClearFilters: false,
  },
);

defineEmits<{ retry: []; clearFilters: [] }>();

const drawerClose = useDrawerClose();
const slots = useSlots();

// A slot whose every v-if is false renders only comments: that is no body, so the card draws no divider over it.
function filled(nodes: VNode[]): boolean {
  return nodes.some((node) => {
    if (node.type === Comment)
      return false;

    return node.type !== Fragment || filled(node.children as VNode[]);
  });
}

// Read during render, so the body appears the moment a result fills the slot.
function bodyShown(): boolean {
  if (props.state !== 'ready')
    return true;

  return filled(slots.default?.() ?? []);
}

const rootClass = computed<string | string[]>(() => {
  if (props.bare)
    return 'gap-3';

  // clip, not hidden: hidden makes the card a scroll box, and then its footer cannot stick to the page's bottom.
  return ['overflow-clip', props.flush
    ? 'h-full'
    : 'rounded-lg border border-border bg-card'];
});

const titleOnPhone = computed<string>(() => {
  if (props.phoneListHead === undefined)
    return '';

  return props.phoneListHead === 'titled'
    ? 'max-md:order-first max-md:basis-full'
    : 'max-md:sr-only';
});

const actionsOnPhone = computed<string>(() => {
  // The actions become parts of the head itself, so the search can take a row of its own.
  if (props.phoneListHead !== undefined)
    return 'max-md:contents';

  return props.actionsLastOnPhone
    ? 'max-sm:order-last max-sm:basis-full max-sm:pt-1'
    : '';
});

const bodyPad = computed<string>(() => {
  if (props.headless)
    return '';

  return props.pad
    ? 'p-4'
    : 'p-2';
});

// How far the body stands from the panel's edge, for a RowGroup in it. No title above it: nothing to line up with.
const panelRows = computed<'list' | 'pad' | undefined>(() => {
  if (props.bare || props.headless)
    return undefined;

  return props.pad
    ? 'pad'
    : 'list';
});

// A row's hover fill stands 8px from the panel's edge and its text 8px further: 16px, the title's px-4. Its corner
// is the panel's radius less those 8px.
const rowTokens = '[--row-pad-x:8px] [--row-radius:calc(var(--radius-lg)-8px)]';

const bodyClass = computed<string | string[]>(() => {
  if (props.bare)
    return '';

  return [
    props.still
      ? 'overflow-hidden'
      : 'overflow-y-auto',
    bodyPad.value,
    props.headless
      ? ''
      : rowTokens,
  ];
});

const footerClass = computed<string | string[]>(() => {
  if (props.bare)
    return '';

  // The footer holds the card's actions (Save): it stays in view at the bottom while a long card scrolls.
  // It stands after the last row instead, so it covers none, when it only shows more rows or only says something.
  // In the frame of a phone the page itself scrolls: a stuck footer would lie behind the bottom bar, which then
  // takes its taps. So there it stands after the last row too.
  return [
    'sticky bottom-0 z-10 bg-card border-t border-border',
    'has-data-[slot=show-more]:static not-has-[button,a,input,textarea]:static max-md:in-data-[slot=frame]:static',
    props.headless
      ? 'p-2'
      : 'px-4 py-3',
  ];
});

const dimmed = useDelayedBusy(() => props.refreshing && props.state === 'ready');
</script>

<template>
  <section
    data-slot="panel-card"
    :data-state="state"
    class="flex min-h-0 min-w-0 flex-col text-card-foreground"
    :class="rootClass"
  >
    <!-- The title keeps its whole width; actions sit beside it when they fit, else on their own row, which they fill
         (the tiny grow leaves the shared row's room to the title).
         The description runs the full width below. -->
    <header
      v-if="!headless"
      class="flex flex-none flex-wrap content-center items-center gap-x-2 gap-y-1"
      :class="[
        bare ? '' : 'min-h-13 px-4 py-2',
        !bare && bodyShown() ? 'border-b border-border' : '',
        phoneListHead ? 'max-md:relative max-md:min-h-0' : '',
      ]"
    >
      <component
        :is="heading"
        class="max-w-full"
        :title="cutTitle ? title : undefined"
        :class="[
          cutTitle ? 'min-w-0 flex-[1_1_8rem] truncate' : 'flex-[1_0_auto]',
          bare ? 'text-sm' : 'text-base',
          tier === 'quiet' ? 'font-medium text-muted-foreground' : 'font-semibold',
          titleOnPhone,
        ]"
      >
        {{ title }}
      </component>
      <div
        v-if="$slots.actions || drawerClose.shown.value"
        data-slot="panel-actions"
        class="flex max-w-full min-w-0 grow-[0.001] flex-wrap items-center gap-2"
        :class="actionsOnPhone"
      >
        <slot name="actions" />
        <Button
          v-if="drawerClose.shown.value"
          data-drawer-close
          variant="ghost"
          size="icon"
          :aria-label="$t('common.close')"
          @click="drawerClose.close"
        >
          <Cross class="size-5" aria-hidden="true" />
        </Button>
      </div>
      <!-- The line keeps its own row; only its text stops at a readable width, or it would move up beside the title. -->
      <p
        v-if="description"
        class="basis-full text-sm text-balance text-muted-foreground"
        :class="phoneListHead ? 'max-md:order-first max-md:grow max-md:basis-40' : ''"
      >
        <span class="block max-w-prose">{{ description }}</span>
      </p>
    </header>
    <div
      v-if="bodyShown()"
      data-slot="panel-body"
      :data-panel-rows="panelRows"
      class="min-h-0 flex-1 transition-opacity"
      :class="[bodyClass, dimmed ? 'opacity-60' : '']"
      :aria-busy="dimmed || undefined"
    >
      <slot v-if="state === 'ready'" />
      <div v-else-if="state === 'loading'" data-slot="panel-loading" :aria-busy="true">
        <PanelSkeleton :shape="skeleton" :count="skeletonCount" />
      </div>
      <slot v-else-if="state === 'empty' && $slots.empty" name="empty" />
      <EmptyState
        v-else-if="state === 'empty'"
        :kind="emptyKind"
        :bare="bare"
        :icon="emptyKind === 'done' ? undefined : false"
        :title="emptyTitle"
        :description="emptyText ?? $t('common.panel.empty')"
        :clearable="canClearFilters && emptyKind === 'filtered'"
        @clear="$emit('clearFilters')"
      />
      <div
        v-else
        data-slot="panel-error"
        role="alert"
        class="flex gap-3 text-sm"
        :class="bare ? 'items-center' : 'h-full flex-col items-center justify-center p-4 text-center'"
      >
        <div class="grid gap-1">
          <span class="text-destructive">{{ errorText ?? $t('common.panel.error') }}</span>
          <span
            v-if="error"
            data-slot="panel-error-reason"
            class="text-balance text-muted-foreground empty:hidden"
          >{{ reasonText(error, $t) }}</span>
          <ErrorId v-if="error" :error="error" />
        </div>
        <Button variant="outline" size="sm" @click="$emit('retry')">{{
          $t('common.panel.retry')
        }}</Button>
      </div>
    </div>
    <footer
      v-if="$slots.footer"
      data-slot="panel-card-footer"
      class="flex flex-none flex-wrap items-center gap-2"
      :class="footerClass"
    >
      <slot name="footer" />
    </footer>
  </section>
</template>
