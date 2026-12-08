<!--
  Top cheerers
  The biggest cheerers by bits, highest first.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .nnz-top-cheerers and change width from 300px to 500px.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue';

const settings = NomNomz.defineSettings({
  count: field.number(5, {
    section: 'content',
    min: 1,
    max: 50,
    step: 1,
  }),
  title: field.text('Top cheerers', { section: 'content' }),
  range: field.select('stream', ['stream', 'sinceReset'], { section: 'content' }),
  resetAt: field.text('', { section: 'content' }),
  accentColor: field.color('', { section: 'appearance' }),
});
const shared = NomNomz.settings;

const totals = ref(new Map<string, number>());

const board = computed(() => [...totals.value]
  .map(([user, bits]) => ({ user, bits }))
  .sort((one, other) => other.bits - one.bits));
const shown = computed(() => board.value.slice(0, Math.max(1, settings.count)));
const emptyRows = computed(() => Math.max(0, settings.count - Math.max(1, shown.value.length)));

/** A test from the dashboard never counts on the real board. */
function onCheer(cheer: NnzWidgetEventMap['cheer'], _type: string, meta?: NnzEventMeta): void {
  const user = cheer.displayName;

  if (meta?.test || !user || !(cheer.bits > 0)) return;

  totals.value.set(user, (totals.value.get(user) ?? 0) + cheer.bits);
}

onMounted(() => {
  NomNomz.on('cheer', onCheer);
});

onUnmounted(() => {
  NomNomz.off('cheer', onCheer);
});
</script>

<template>
  <div class="nnz-widget nnz-card nnz-placed nnz-top-cheerers" :data-anchor="shared.anchor">
    <div class="nnz-chip">{{ settings.title }}</div>
    <TransitionGroup name="nnz" tag="div">
      <div v-for="(cheerer, i) in shown" :key="cheerer.user" class="nnz-row" :class="{ 'is-first': i === 0 }">
        <span class="nnz-num">{{ i + 1 }}</span>
        <span class="nnz-grow">{{ cheerer.user }}</span>
        <span class="nnz-end">{{ cheerer.bits }}</span>
      </div>
    </TransitionGroup>
    <div v-if="shown.length === 0" class="nnz-row nnz-sub">No bits yet. Your move.</div>
    <div v-for="row in emptyRows" :key="`pad${row}`" class="nnz-row nnz-pad" aria-hidden="true"><span class="nnz-grow">&nbsp;</span></div>
  </div>
</template>

<style scoped>
.nnz-top-cheerers {
  width: 300px;
}
</style>
