<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts" generic="T">
// The V11 long list (chat, people, history, logs): only the rows in view are in the DOM, so 10,000
// rows scroll as fast as 10. Rows are keyed by the item (not by position) and measured as they
// render, so a row may wrap. Give it the height the parent allows (flex-1 min-h-0 or a fixed height).
// stick: a chat-style list. At the bottom it stays at the bottom as rows arrive. Scrolled up, the
// reader keeps their place, new rows are counted, and one button returns to the bottom.
import {
  elementScroll,
  observeElementRect,
  useVirtualizer,
  type PartialKeys,
  type VirtualizerOptions,
} from '@tanstack/vue-virtual';
import { computed, nextTick, onMounted, ref, watch, type ComponentPublicInstance, type VNode } from 'vue';
import ArrowDown from '~icons/nnz/arrow-down';

import { Button } from '@/components/ui/button';
import { useArrivalAnnouncement } from '@/composables/useArrivalAnnouncement';
import { lookup } from '@/lib/array';

const props = withDefaults(
  defineProps<{
    items: readonly T[];
    itemKey: (item: T, index: number) => string | number;
    estimateSize: number;
    label: string;
    stick?: boolean;
    pauseOnHover?: boolean;
    // The owner holds the feed still, for example while the menu of one row is open.
    hold?: boolean;
    // A stick list only: the row that sits at the top of the view while the rows from it to the end are
    // fewer than a view holds. Empty room under the last row makes that possible, and shrinks as rows arrive.
    topRow?: number;
    // A stick list only: what a screen reader hears of a new row, or null for a row that is only counted.
    spoken?: (item: T) => string | null;
  }>(),
  {
    stick: false,
    pauseOnHover: false,
    hold: false,
    topRow: undefined,
    spoken: undefined,
  },
);

defineSlots<{ default(props: { item: T; index: number }): VNode[] }>();

// The last row came into view: the owner may load the next page. Asked once per list length.
const emit = defineEmits<{ end: [] }>();

const AT_BOTTOM_SLACK = 8;
const OVERSCAN = 8;

const scrollArea = ref<HTMLElement | null>(null);
const atBottom = ref(true);
const newBelow = ref(0);
// pauseOnHover: the pointer is over the feed, so new rows do not move it.
const hovering = ref(false);
const held = computed(() =>
  props.hold || (props.pauseOnHover && hovering.value));
// Stoney 2026-12-24: "when it doesn't it doesn't tell me it stopped autoscrolling". A pointer that only passes
// over the feed stops nothing until a row arrives.
const paused = computed(() =>
  props.stick && (!atBottom.value || newBelow.value > 0));

type Options = PartialKeys<
  VirtualizerOptions<HTMLElement, Element>,
  'observeElementRect' | 'observeElementOffset' | 'scrollToFn'
>;

const tailRoom = ref(0);

// The height of the view the size observer last told of.
let reportedHeight: number | undefined;

// Where the list last scrolled by itself, to follow its end or to keep the rows in place. The scroll event of
// such a move says nothing about the reader. A key press or a jump to a row does: that is the reader's own move.
let ownOffset: number | undefined;
let readerMoves = false;

const options = computed(() => ({
  count: props.items.length,
  paddingEnd: tailRoom.value,
  getScrollElement: () => scrollArea.value,
  estimateSize: () => props.estimateSize,
  getItemKey: (index: number) => props.itemKey(props.items[index]!, index),
  overscan: OVERSCAN,
  // Also while the feed is held: 'end' keeps the rows in place when a full list drops its oldest.
  anchorTo: props.stick
    ? 'end'
    : 'start',
  scrollEndThreshold: AT_BOTTOM_SLACK,
  scrollToFn: (offset, move, instance) => {
    const own = !readerMoves;

    ownOffset = own
      ? offset + (move.adjustments ?? 0)
      : undefined;

    elementScroll(offset, move, instance);

    // The browser stops at the end of the rows it has drawn so far.
    if (own) {
      ownOffset = instance.scrollElement?.scrollTop;
    }
  },
  observeElementRect: (instance, report) => {
    return observeElementRect(instance, (rect) => {
      const height = instance.scrollElement?.clientHeight;
      const resized = reportedHeight !== undefined && reportedHeight !== height;

      reportedHeight = height;
      report(rect);

      if (resized) {
        followViewport();
      }
    });
  },
}) as const satisfies Options);
const virtualizer = useVirtualizer(options);

const lastShown = computed(() =>
  virtualizer.value.getVirtualItems().at(-1)?.index ?? -1);
let askedAt = 0;

watch([lastShown, () => props.items.length], ([last, count]: [number, number]) => {
  if (count === 0 || count === askedAt || last < count - 1) return;

  askedAt = count;
  emit('end');
});

function measure(element: Element | ComponentPublicInstance | null): void {
  if (element instanceof Element) {
    virtualizer.value.measureElement(element);
  }
}

// The live height: a list that grew scrolls before the virtualizer hears of its new size.
function viewportHeight(element: HTMLElement): number {
  return element.clientHeight;
}

// The room under the last row that lets topRow reach the top: a view minus the rows from topRow to the end.
function measureTailRoom(): void {
  const element = scrollArea.value;
  const cache = virtualizer.value.measurementsCache;
  const first = props.topRow === undefined
    ? undefined
    : cache[props.topRow];
  const last = cache.at(-1);

  if (!element || !first || !last) {
    tailRoom.value = 0;

    return;
  }

  tailRoom.value = Math.max(0, viewportHeight(element) - (last.end - first.start));
}

function maxOffset(element: HTMLElement): number {
  return Math.max(0, virtualizer.value.getTotalSize() - viewportHeight(element));
}

// The row in the middle of the view, kept while the reader scrolls.
let middleIndex: number | null = null;

function middleRow(element: HTMLElement): number | null {
  const middle = element.scrollTop + viewportHeight(element) / 2;
  // The cache, not the rendered window: the window catches up with this scroll only on its next render.
  const row = virtualizer.value.measurementsCache.find((item) =>
    item.end > middle);

  return row?.index ?? null;
}

// A side panel narrows the list, the rows rewrap and their heights change. Every row above the middle
// row moves the scroll by its change, in the same measure step and so before paint: the middle row stays
// still (owner 2026-10-14: "chat layout shifts when selecting a user", "it still bounces down and up").
// A chat list at the bottom stays there through anchorTo: 'end'.
virtualizer.value.shouldAdjustScrollPositionOnItemSizeChange = (item, _delta, instance) =>
  middleIndex === null
    ? item.end <= (instance.scrollOffset ?? 0)
    : item.index < middleIndex;

function onScroll(): void {
  const element = scrollArea.value;

  if (!element) return;

  middleIndex = middleRow(element);

  // The view has a new height the observer has yet to report: a late scroll event says nothing about the reader.
  if (reportedHeight !== undefined && reportedHeight !== viewportHeight(element)) return;

  if (maxOffset(element) - element.scrollTop <= AT_BOTTOM_SLACK) {
    atBottom.value = true;
    newBelow.value = 0;
  } else if (ownOffset === undefined || Math.abs(element.scrollTop - ownOffset) > 1) {
    atBottom.value = false;
  }
}

function moveForReader(move: () => void): void {
  readerMoves = true;
  move();
  readerMoves = false;
}

// While the list follows its newest row, the row the top edge cuts through is not drawn and takes no tap,
// unless that would empty a third of the view. Scrolling up shows it.
function isCutAtTop(row: { start: number; end: number }): boolean {
  const element = scrollArea.value;

  if (!props.stick || !atBottom.value || !element)
    return false;

  // The virtualizer counts a measured row's growth ahead, also past the end, where the browser never scrolls to.
  const top = Math.min(virtualizer.value.scrollOffset ?? 0, maxOffset(element));

  return row.start < top - 1 && row.end > top + 1 && row.end - top < viewportHeight(element) / 3;
}

function scrollToBottom(): void {
  const element = scrollArea.value;

  if (props.items.length === 0 || !element) return;

  // With room under the last row, the bottom is the offset that puts topRow at the top, not the last row.
  if (props.topRow !== undefined) {
    virtualizer.value.scrollToOffset(maxOffset(element));

    return;
  }

  virtualizer.value.scrollToIndex(props.items.length - 1, { align: 'end' });
}

watch(
  [() => props.items.length, () => props.topRow, () => virtualizer.value.getTotalSize()],
  measureTailRoom,
  { flush: 'post' },
);

// The room appeared, grew or shrank: a reader at the bottom stays at the bottom of it.
watch(tailRoom, () => {
  if (!props.stick || !atBottom.value || held.value) return;

  scrollToBottom();
}, { flush: 'post' });

// A row that turned out higher than its estimate moves the end away without a scroll event: on a phone the feed
// opened a few lines above its newest row.
watch(() => virtualizer.value.getTotalSize(), () => {
  if (!props.stick || !atBottom.value || held.value || newBelow.value > 0) return;

  scrollToBottom();
}, { flush: 'post' });

// A line opened or closed under the list. The last row stays in view, also under the pointer; only rows
// that arrived while the pointer held the feed keep waiting for it to leave.
function followViewport(): void {
  // A taller view can bring a reader who was above the end down to it.
  if (!atBottom.value) {
    onScroll();
  }

  if (!props.stick || !atBottom.value || newBelow.value > 0) return;

  measureTailRoom();
  scrollToBottom();
}

function onPointerEnter(): void {
  hovering.value = true;
}

function onPointerLeave(): void {
  hovering.value = false;
}

// Letting go resumes the feed: a reader who was at the bottom goes on to the newest row.
watch(held, async (holding) => {
  if (holding || !props.stick || !atBottom.value) return;

  await nextTick();
  jumpToBottom();
});

function jumpToBottom(): void {
  newBelow.value = 0;
  scrollToBottom();
}

function scrollBy(delta: number): void {
  const element = scrollArea.value;

  if (!element) return;

  const wanted = Math.max(0, element.scrollTop + delta);
  const offset = Math.min(maxOffset(element), wanted);

  moveForReader(() => virtualizer.value.scrollToOffset(offset));
}

function onKey(event: KeyboardEvent): void {
  const element = scrollArea.value;

  if (!element || event.target !== element) return;

  const page = viewportHeight(element);
  const moves = {
    ArrowDown: () => scrollBy(props.estimateSize),
    ArrowUp: () => scrollBy(-props.estimateSize),
    PageDown: () => scrollBy(page),
    PageUp: () => scrollBy(-page),
    Home: () => scrollBy(-element.scrollTop),
    End: () => scrollBy(maxOffset(element) - element.scrollTop),
  } as const satisfies Record<string, () => void>;
  const move = lookup(moves, event.key);

  if (!move) return;

  event.preventDefault();
  move();
}

const keys = computed(() =>
  props.items.map((item, index) => props.itemKey(item, index)));

const { announcement, announce } = useArrivalAnnouncement((arrived) =>
  props.items
    .filter((_item, index) => arrived.has(keys.value[index]!))
    .map((item) => props.spoken?.(item) ?? null));

// The rows after the newest one that was already there. A first fill, or a whole other list, is not news.
function addedAtEnd(now: readonly (string | number)[], known: ReadonlySet<string | number>) {
  const added = [...now].reverse().findIndex((key) => known.has(key));

  return now.slice(now.length - Math.max(0, added));
}

// The rows, not their number, tell what is new: a full chat drops its oldest line for every new one
// (Stoney 2026-12-24, live: "my autoscroll is broken").
watch(keys, async (now, before) => {
  if (!props.stick) return;

  const known = new Set(before);
  const arrived = now.filter((key) => !known.has(key)).length;

  if (arrived === 0) {
    if (now.length < before.length) {
      newBelow.value = 0;
    }

    return;
  }

  if (props.spoken) {
    announce(addedAtEnd(now, known));
  }

  if (atBottom.value && !held.value) {
    await nextTick();
    scrollToBottom();
  } else {
    newBelow.value += arrived;
  }
});

// The owner can bring one row into view, for example the oldest line that still needs an answer.
function scrollToRow(index: number): void {
  moveForReader(() => virtualizer.value.scrollToIndex(index, { align: 'start' }));
}

defineExpose({ scrollToRow });

onMounted(async () => {
  if (!props.stick) return;

  await nextTick();
  measureTailRoom();
  scrollToBottom();
});
</script>

<template>
  <div class="relative flex min-h-0 flex-1 flex-col">
    <div
      ref="scrollArea"
      data-virtual-scroll
      tabindex="0"
      role="region"
      :aria-label="label"
      class="min-h-0 flex-1 overflow-y-auto rounded-lg -outline-offset-2!"
      @scroll.passive="onScroll"
      @pointerenter="onPointerEnter"
      @pointerleave="onPointerLeave"
      @keydown="onKey"
    >
      <div
        role="list"
        class="relative w-full"
        :style="{ height: `${virtualizer.getTotalSize()}px` }"
      >
        <div
          v-for="row in virtualizer.getVirtualItems()"
          :key="String(row.key)"
          :ref="measure"
          role="listitem"
          :data-index="row.index"
          :data-key="String(row.key)"
          :aria-posinset="row.index + 1"
          :aria-setsize="items.length"
          class="absolute top-0 left-0 w-full"
          :class="{ 'pointer-events-none opacity-0': isCutAtTop(row) }"
          :style="{ transform: `translateY(${row.start}px)` }"
        >
          <slot :item="items[row.index]!" :index="row.index" />
        </div>
      </div>
    </div>
    <p v-if="spoken" data-arrivals role="status" class="sr-only">{{ announcement }}</p>
    <Button
      v-if="paused"
      data-new-below
      variant="secondary"
      size="sm"
      :aria-label="newBelow > 0 ? undefined : $t('common.list.toNewest')"
      class="absolute bottom-3 left-1/2 -translate-x-1/2 border border-warning shadow-md"
      @click="jumpToBottom"
    >
      <!-- Short without new rows: on a phone it lies over the last line, which must stay free to tap. -->
      {{ newBelow > 0 ? $t('common.list.newBelow', { count: newBelow }) : $t('common.list.paused') }}
      <ArrowDown aria-hidden="true" />
    </Button>
  </div>
</template>
