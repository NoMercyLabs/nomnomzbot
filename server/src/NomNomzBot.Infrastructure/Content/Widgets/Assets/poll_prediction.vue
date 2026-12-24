<!--
  Poll and prediction
  The live bars of a poll or a prediction. The winner stands out at the end, then the card leaves.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .nnz-pollpred and change width from 30.813rem to 54.375rem.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue';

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
  anchor: field.select('left', {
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
  maxHeight: field.number(0, {
    label: 'Max height (px, 0 = unlimited)',
    help: 'Limits how tall the list can grow. Anything past it is cut off. 0 keeps the full height.',
    section: 'Layout',
    min: 0,
    max: 4000,
    step: 1,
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
  colors: field.json<{ bar?: string; track?: string }>({}, {
    label: 'Colors',
    help: 'Optional per-outcome color overrides as a JSON object.',
    section: 'Appearance',
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

type PollType = 'poll_begin' | 'poll_end' | 'poll_progress';
type PredictionType =
  | 'prediction_begin' |
  'prediction_end' |
  'prediction_lock' |
  'prediction_progress';

interface Bar {
  id: string;
  label: string;
  value: number;
}

interface Round {
  kind: 'Poll' | 'Prediction';
  title: string;
  bars: Bar[];
  state: '' | 'LOCKED' | 'RESULT';
  winner?: string | null;
}

const RESULT_SHOW_MS = 8000;
const TEST_SHOW_MS = 8000;

const round = ref<Round>();
const testRound = ref<Round>();
let hideTimer: number | undefined;
let testTimer: number | undefined;

const shown = computed(() => testRound.value ?? round.value);

const total = computed(() => shown.value?.bars.reduce((sum, bar) => sum + bar.value, 0) ?? 0);

const barColors = computed(() => ({
  '--bar': settings.colors.bar || 'var(--nnz-fill)',
  '--track': settings.colors.track || 'var(--nnz-track)',
  ...(settings.maxHeight > 0
    ? { maxHeight: `${settings.maxHeight}px`, overflowY: 'hidden' as const }
    : {}),
}));

function percent(bar: Bar): number {
  return total.value > 0
    ? Math.round((bar.value / total.value) * 100)
    : 0;
}

function hide(): void {
  round.value = undefined;
}

function endTest(): void {
  testRound.value = undefined;
}

/** A test from the dashboard shows for a short time. A real event ends it at once. */
function show(next: Round, meta?: NnzEventMeta): void {
  next.title ||= shown.value?.title || next.kind;
  window.clearTimeout(testTimer);

  if (meta?.test) {
    testRound.value = next;
    testTimer = window.setTimeout(endTest, TEST_SHOW_MS);

    return;
  }

  endTest();
  window.clearTimeout(hideTimer);
  round.value = next;

  if (next.state === 'RESULT') {
    hideTimer = window.setTimeout(hide, RESULT_SHOW_MS);
  }
}

function onPoll(poll: NnzWidgetEventMap[PollType], type: PollType, meta?: NnzEventMeta): void {
  show({
    kind: 'Poll',
    title: poll.title,
    bars: poll.choices.map((choice) => ({
      id: choice.id,
      label: choice.title,
      value: (choice.votes || 0) + (choice.channelPointsVotes || 0),
    })),
    state: type === 'poll_end'
      ? 'RESULT'
      : '',
    winner: 'winningChoiceId' in poll
      ? poll.winningChoiceId
      : undefined,
  }, meta);
}

function stateOf(type: PredictionType): Round['state'] {
  if (type === 'prediction_end')
    return 'RESULT';

  return type === 'prediction_lock'
    ? 'LOCKED'
    : '';
}

function onPrediction(
  prediction: NnzWidgetEventMap[PredictionType],
  type: PredictionType,
  meta?: NnzEventMeta,
): void {
  show({
    kind: 'Prediction',
    title: prediction.title,
    bars: prediction.outcomes.map((outcome) => ({
      id: outcome.id,
      label: outcome.title,
      value: outcome.channelPoints || 0,
    })),
    state: stateOf(type),
    winner: 'winningOutcomeId' in prediction
      ? prediction.winningOutcomeId
      : undefined,
  }, meta);
}

onMounted(() => {
  NomNomz.on('poll_begin', onPoll);
  NomNomz.on('poll_progress', onPoll);
  NomNomz.on('poll_end', onPoll);
  NomNomz.on('prediction_begin', onPrediction);
  NomNomz.on('prediction_progress', onPrediction);
  NomNomz.on('prediction_lock', onPrediction);
  NomNomz.on('prediction_end', onPrediction);
});

onUnmounted(() => {
  window.clearTimeout(hideTimer);
  window.clearTimeout(testTimer);
  NomNomz.off('poll_begin', onPoll);
  NomNomz.off('poll_progress', onPoll);
  NomNomz.off('poll_end', onPoll);
  NomNomz.off('prediction_begin', onPrediction);
  NomNomz.off('prediction_progress', onPrediction);
  NomNomz.off('prediction_lock', onPrediction);
  NomNomz.off('prediction_end', onPrediction);
});
</script>

<template>
  <Transition name="nnz">
    <div
      v-if="shown"
      class="nnz-widget nnz-card nnz-placed nnz-pollpred"
      :data-anchor="settings.anchor"
      :style="barColors"
    >
      <div class="head">
        <span class="nnz-chip kind">{{ shown.kind.toUpperCase() }}</span>
        <span v-if="shown.state" class="nnz-sub state">{{ shown.state }}</span>
      </div>
      <div class="nnz-title title">{{ shown.title }}</div>
      <div v-for="bar in shown.bars" :key="bar.id" class="choice" :class="{ won: shown.winner && bar.id === shown.winner }">
        <div class="row">
          <span class="label">{{ bar.label }}</span>
          <span class="value">{{ percent(bar) }}%</span>
        </div>
        <div class="nnz-track track"><div class="nnz-fill fill" :style="{ width: `${percent(bar)}%` }" /></div>
      </div>
    </div>
  </Transition>
</template>

<style scoped>
.nnz-pollpred {
  width: 30.813rem;
  pointer-events: none;
}
.head {
  display: flex;
  justify-content: space-between;
  align-items: center;
  margin-bottom: calc(8 * var(--nnz-u));
}
/* The chip's own margin would push the state text below the chip's middle; the row carries it. */
.head .kind {
  margin-bottom: 0;
}
.state {
  font-size: 1.087rem;
  font-weight: 800;
  letter-spacing: 0.091rem;
}
.title {
  margin: 0.181rem 0 0.725rem;
  font-size: 1.813rem;
}
.choice {
  margin-top: 0.725rem;
}
.choice.won .label,
.choice.won .value {
  color: var(--nnz-accent-text);
  font-weight: 800;
}
.row {
  display: flex;
  justify-content: space-between;
  gap: 0.725rem;
  font-size: 1.269rem;
  font-weight: 700;
}
.label {
  min-width: 0;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
.value {
  flex: none;
  font-variant-numeric: tabular-nums;
}
.track {
  margin-top: 0.362rem;
  background: var(--track);
}
.fill {
  background: var(--bar);
}
</style>
