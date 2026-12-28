<!--
  Goal bar
  Shows how close you are to your follower, sub or bits goal.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .nnz-goal and change width from 47.125rem to 81.5rem.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, watch } from 'vue';

// The page itself applies the theme and layout settings: the style part reads them as --nnz-edge, --nnz-m-top and the rem size.
const settings = NomNomz.defineSettings({
  overlayTheme: field.select('sticker', {
    sticker: 'Sticker (white card, bold outline)',
    ink: 'Ink (black pills, quiet)',
    print: 'Print (lime poster, halftone dots)',
    classic: 'Classic (dark see-through panel)',
  }, {
    label: 'Theme',
    help: 'The look of this widget. Pick the same theme on every widget for one matching set.',
    section: 'Appearance',
  }),
  anchor: field.select('bottom', {
    'top-left': 'Top left',
    top: 'Top',
    'top-right': 'Top right',
    left: 'Left',
    center: 'Center',
    right: 'Right',
    'bottom-left': 'Bottom left',
    bottom: 'Bottom',
    'bottom-right': 'Bottom right',
  }, {
    label: 'Position on screen',
    help: 'Which edge or corner of the browser source this overlay sticks to.',
    section: 'Layout',
  }),
  edgeOffset: field.number(4, {
    label: 'Distance from the edge (px)',
    help: 'The gap between the overlay and the edge it sticks to.',
    section: 'Layout',
    min: 0,
    max: 2000,
    step: 1,
  }),
  scale: field.number(100, {
    label: 'Size (%)',
    help: 'Makes the whole overlay smaller or bigger. 100 is the normal size.',
    section: 'Layout',
    min: 50,
    max: 200,
    step: 5,
  }),
  marginTop: field.number(null, {
    label: 'Top margin (px)',
    help: 'The gap to the top edge. Leave it empty to use the distance from the edge.',
    section: 'Layout',
    min: 0,
    max: 2000,
    step: 1,
  }),
  marginRight: field.number(null, {
    label: 'Right margin (px)',
    help: 'The gap to the right edge. Leave it empty to use the distance from the edge.',
    section: 'Layout',
    min: 0,
    max: 2000,
    step: 1,
  }),
  marginBottom: field.number(null, {
    label: 'Bottom margin (px)',
    help: 'The gap to the bottom edge. Leave it empty to use the distance from the edge.',
    section: 'Layout',
    min: 0,
    max: 2000,
    step: 1,
  }),
  marginLeft: field.number(null, {
    label: 'Left margin (px)',
    help: 'The gap to the left edge. Leave it empty to use the distance from the edge.',
    section: 'Layout',
    min: 0,
    max: 2000,
    step: 1,
  }),
  metric: field.select('followers', {
    followers: 'Followers',
    subs: 'Subscribers',
    bits: 'Bits',
  }, {
    label: 'Metric',
    section: 'Content',
  }),
  target: field.number(100, {
    label: 'Target',
    section: 'Content',
    min: 0,
  }),
  start: field.number(0, {
    label: 'Starting value',
    section: 'Content',
    min: 0,
  }),
  startDate: field.text('', {
    label: 'Goal start date',
    help: 'A bits goal counts the Twitch bits stored for this channel from this date (for example 2026-10-01). Leave it empty and the bar shows no bits total.',
    section: 'Content',
  }),
  resetCadence: field.text('', {
    label: 'Reset cadence label',
    help: 'Shown beside the bar, e.g. "this month".',
    section: 'Content',
  }),
  colors: field.json<{
    bar?: string;
    track?: string;
    text?: string;
  }>({}, {
    label: 'Colors',
    help: 'Optional color overrides as a JSON object.',
    section: 'Appearance',
  }),
  labels: field.json<{ title?: string }>({}, {
    label: 'Labels',
    help: 'Optional label overrides (e.g. a custom title) as a JSON object.',
    section: 'Appearance',
  }),
});

const TITLES = {
  followers: 'Follower Goal',
  subs: 'Sub Goal',
  bits: 'Bits Goal',
} as const satisfies Record<typeof settings.metric, string>;

// A goal event brings its own target, so the target is kept here and not read from the settings.
const target = ref(settings.target);
const value = ref(settings.start);

const TEST_SHOW_MS = 8000;
let beforeTest: { value: number; target: number } | undefined;
let testTimer: number | undefined;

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

/** Puts the real goal back after a test. */
function endTest(): void {
  window.clearTimeout(testTimer);

  if (!beforeTest) return;

  value.value = beforeTest.value;
  target.value = beforeTest.target;
  beforeTest = undefined;
}

/** A test from the dashboard never moves the real goal. */
function add(metric: typeof settings.metric, amount: number, meta?: NnzEventMeta): void {
  if (!meta?.test && settings.metric === metric) {
    endTest();
    value.value += amount;
  }
}

/** A test goal shows for a short time, then the real one comes back. A real goal ends it at once. */
function onGoal(goal: NnzWidgetEventMap['goal'], _type: string, meta?: NnzEventMeta): void {
  if (goal.metric !== settings.metric) return;

  if (meta?.test) {
    beforeTest ??= { value: value.value, target: target.value };
    window.clearTimeout(testTimer);
    testTimer = window.setTimeout(endTest, TEST_SHOW_MS);
  } else {
    endTest();
  }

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

/** A Kick gift and a Super Chat come in as a cheer too, but they are not bits. No platform means Twitch. */
function onCheer(cheer: NnzWidgetEventMap['cheer'], _type: string, meta?: NnzEventMeta): void {
  if ((cheer.provider || 'twitch') !== 'twitch') return;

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
  window.clearTimeout(testTimer);
  NomNomz.off('goal', onGoal);
  NomNomz.off('follow', onFollow);
  NomNomz.off('subscription', onSub);
  NomNomz.off('gift', onGift);
  NomNomz.off('cheer', onCheer);
});
</script>

<template>
  <div class="nnz-widget nnz-card nnz-placed nnz-goal" :data-anchor="settings.anchor" :style="barColors">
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
  width: 47.125rem;
  color: var(--text);
}
.row {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: var(--nnz-gap);
  margin-bottom: 0.906rem;
}
.title {
  font-size: 1.813rem;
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
  margin-top: 0.725rem;
  font-size: 1.178rem;
}
.pct {
  font-weight: 700;
  font-variant-numeric: tabular-nums;
}
.cadence {
  text-transform: uppercase;
  letter-spacing: 0.054rem;
}
</style>
