<!--
  Sub train
  How many subs came in lately. It leaves by itself when no new sub arrives.

  Have fun making changes to this file and make it your own!

  Try this first: find "All aboard." below and write your own text there.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue';

const settings = NomNomz.defineSettings({
  windowMs: field.number(300000, {
    section: 'behaviour',
    min: 0,
    step: 1000,
  }),
  accentColor: field.color('', { section: 'appearance' }),
});
const shared = NomNomz.settings;

const TEST_SHOW_MS = 10000;

const DEFAULT_WINDOW_MS = 300000;

/** The time of each sub; a gift of five is five times. */
const subTimes = ref<number[]>([]);
const testCount = ref(0);
const now = ref(Date.now());
let ticker: number | undefined;
let testTimer: number | undefined;

const count = computed(() => subTimes.value.filter(isRecent).length + testCount.value);

function isRecent(time: number): boolean {
  return time >= now.value - (settings.windowMs || DEFAULT_WINDOW_MS);
}

/** A test from the dashboard shows for a short time and never joins the real train. */
function showTest(amount: number): void {
  testCount.value += amount;
  window.clearTimeout(testTimer);

  testTimer = window.setTimeout(() => {
    testCount.value = 0;
  }, TEST_SHOW_MS);
}

/** After a reload an older sub keeps its own time. */
function timeOf(meta?: NnzEventMeta): number {
  const replayed = meta?.replay && meta.occurredAt
    ? Date.parse(meta.occurredAt)
    : Number.NaN;

  return replayed || Date.now();
}

function add(amount: number, meta?: NnzEventMeta): void {
  if (meta?.test) {
    showTest(amount);

    return;
  }

  const time = timeOf(meta);

  for (let i = 0; i < amount; i++) {
    subTimes.value.push(time);
  }

  now.value = Date.now();
}

function tick(): void {
  now.value = Date.now();

  if (!subTimes.value.every(isRecent)) {
    subTimes.value = subTimes.value.filter(isRecent);
  }
}

function onSub(
  _sub: NnzWidgetEventMap['resub'] | NnzWidgetEventMap['subscription'],
  _type: string,
  meta?: NnzEventMeta,
): void {
  add(1, meta);
}

function onGift(gift: NnzWidgetEventMap['gift'], _type: string, meta?: NnzEventMeta): void {
  add(Math.max(1, gift.count || 1), meta);
}

onMounted(() => {
  NomNomz.on('subscription', onSub);
  NomNomz.on('resub', onSub);
  NomNomz.on('gift', onGift);
  ticker = window.setInterval(tick, 1000);
});

onUnmounted(() => {
  NomNomz.off('subscription', onSub);
  NomNomz.off('resub', onSub);
  NomNomz.off('gift', onGift);
  window.clearInterval(ticker);
  window.clearTimeout(testTimer);
});
</script>

<template>
  <div class="nnz-widget nnz-placed nnz-sub-train" :data-anchor="shared.anchor">
    <Transition name="nnz">
      <div v-if="count > 0" class="nnz-pill">
        <span class="nnz-sub label">Sub train. All aboard.</span>
        <span class="nnz-title nnz-accent-text count">×{{ count }}</span>
      </div>
    </Transition>
  </div>
</template>

<style scoped>
.label {
  white-space: nowrap;
}
.count {
  font-variant-numeric: tabular-nums;
}
</style>
