<!--
  Goal bar
  Shows how close you are to your follower, sub or bits goal.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .nnz-goal and change width from 520px to 900px.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, watch } from 'vue';

const settings = NomNomz.defineSettings({
  metric: field.select('followers', ['followers', 'subs', 'bits'], { section: 'content' }),
  target: field.number(100, { section: 'content', min: 0 }),
  start: field.number(0, { section: 'content', min: 0 }),
  startDate: field.text('', { section: 'content' }),
  resetCadence: field.text('', { section: 'content' }),
  colors: field.json<{
    bar?: string;
    track?: string;
    text?: string;
  }>({}, { section: 'appearance' }),
  labels: field.json<{ title?: string }>({}, { section: 'appearance' }),
});
const shared = NomNomz.settings;

const TITLES = {
  followers: 'Follower Goal',
  subs: 'Sub Goal',
  bits: 'Bits Goal',
} as const satisfies Record<typeof settings.metric, string>;

// A goal event brings its own target, so the target is kept here and not read from the settings.
const target = ref(settings.target);
const value = ref(settings.start);

const title = computed(() => settings.labels.title || TITLES[settings.metric]);

const percent = computed(() => {
  const span = target.value - settings.start;

  if (span <= 0)
    return 0;

  const reached = Math.round(((value.value - settings.start) / span) * 100);

  return Math.max(0, Math.min(100, reached));
});

const barColors = computed(() => ({
  '--bar': settings.colors.bar || 'var(--nnz-fill)',
  '--track': settings.colors.track || 'var(--nnz-track)',
  '--text': settings.colors.text || 'var(--nnz-text)',
}));

/** A test from the dashboard never moves the real goal. */
function add(metric: typeof settings.metric, amount: number, meta?: NnzEventMeta): void {
  if (!meta?.test && settings.metric === metric) {
    value.value += amount;
  }
}

function onGoal(goal: NnzWidgetEventMap['goal']): void {
  if (goal.metric !== settings.metric) return;

  if (Number.isFinite(goal.value)) {
    value.value = goal.value;
  }

  if (goal.target > 0) {
    target.value = goal.target;
  }
}

function onFollow(_follow: NnzWidgetEventMap['follow'], _type: string, meta?: NnzEventMeta): void {
  add('followers', 1, meta);
}

function onSub(_sub: NnzWidgetEventMap['subscription'], _type: string, meta?: NnzEventMeta): void {
  add('subs', 1, meta);
}

function onGift(gift: NnzWidgetEventMap['gift'], _type: string, meta?: NnzEventMeta): void {
  add('subs', Math.max(1, gift.count || 1), meta);
}

function onCheer(cheer: NnzWidgetEventMap['cheer'], _type: string, meta?: NnzEventMeta): void {
  add('bits', Math.max(0, cheer.bits || 0), meta);
}

watch(() => settings.target, (next) => {
  target.value = next;
});

watch(() => settings.start, (next) => {
  value.value = Math.max(value.value, next);
});

onMounted(() => {
  NomNomz.on('goal', onGoal);
  NomNomz.on('follow', onFollow);
  NomNomz.on('subscription', onSub);
  NomNomz.on('gift', onGift);
  NomNomz.on('cheer', onCheer);
});

onUnmounted(() => {
  NomNomz.off('goal', onGoal);
  NomNomz.off('follow', onFollow);
  NomNomz.off('subscription', onSub);
  NomNomz.off('gift', onGift);
  NomNomz.off('cheer', onCheer);
});
</script>

<template>
  <div class="nnz-widget nnz-card nnz-placed nnz-goal" :data-anchor="shared.anchor" :style="barColors">
    <div class="row">
      <span class="nnz-title title">{{ title }}</span>
      <span class="nnz-num count">{{ value }} / {{ target }}</span>
    </div>
    <div class="nnz-track bar"><div class="nnz-fill fill" :style="{ width: `${percent}%` }" /></div>
    <div class="foot nnz-sub">
      <span class="pct">{{ percent }}%</span>
      <span v-if="settings.resetCadence" class="cadence">{{ settings.resetCadence }}</span>
    </div>
  </div>
</template>

<style scoped>
.nnz-goal {
  width: 520px;
  color: var(--text);
}
.row {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: var(--nnz-gap);
  margin-bottom: 10px;
}
.title {
  font-size: 20px;
  color: var(--text);
}
.bar {
  background: var(--track);
}
.fill {
  background: var(--bar);
}
.foot {
  display: flex;
  justify-content: space-between;
  margin-top: 8px;
  font-size: 13px;
}
.pct {
  font-weight: 700;
  font-variant-numeric: tabular-nums;
}
.cadence {
  text-transform: uppercase;
  letter-spacing: 0.6px;
}
</style>
