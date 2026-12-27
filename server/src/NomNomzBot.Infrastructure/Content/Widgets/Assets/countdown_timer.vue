<!--
  Countdown timer
  A countdown to a date and time, or for a fixed length. A target wins over a length.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .time and change font-size from 4.712rem to 8.7rem.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { onMounted, onUnmounted, ref, watch } from 'vue';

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
  anchor: field.select('center', {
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
  target: field.dateTime('', {
    label: 'Count down to',
    help: 'The date and time it counts down to, on the clock of this device. Leave it empty to use the duration.',
    section: 'Content',
  }),
  durationSeconds: field.duration(0, {
    label: 'Duration',
    help: 'How long it counts, in minutes and seconds. It starts again each time the source loads.',
    section: 'Content',
    min: 0,
  }),
  label: field.text('Starting soon', {
    label: 'Label',
    section: 'Content',
  }),
  onCompleteText: field.text('', {
    label: 'On-complete text',
    section: 'Content',
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

const TICK_MS = 250;
const IDLE = -1;

const remainingMs = ref(IDLE);
let endAt = 0;
let ticker: number | undefined;

function twoDigits(value: number): string {
  return String(value).padStart(2, '0');
}

function clockText(ms: number): string {
  const total = Math.ceil(ms / 1000);
  const hours = Math.floor(total / 3600);
  const minutes = Math.floor((total % 3600) / 60);
  const seconds = twoDigits(total % 60);

  return hours > 0
    ? `${hours}:${twoDigits(minutes)}:${seconds}`
    : `${minutes}:${seconds}`;
}

function endTime(): number {
  if (settings.target)
    return Date.parse(settings.target) || 0;

  return settings.durationSeconds > 0
    ? Date.now() + settings.durationSeconds * 1000
    : 0;
}

function update(): void {
  remainingMs.value = endAt > 0
    ? Math.max(0, endAt - Date.now())
    : IDLE;
}

function start(): void {
  endAt = endTime();
  update();
}

// Only a new target or length starts the countdown again, not a new label.
watch(() => [settings.target, settings.durationSeconds], start, { immediate: true });

onMounted(() => {
  ticker = window.setInterval(update, TICK_MS);
});

onUnmounted(() => {
  window.clearInterval(ticker);
});
</script>

<template>
  <div v-if="remainingMs >= 0" class="nnz-widget nnz-card nnz-enter nnz-placed nnz-countdown" :data-anchor="settings.anchor">
    <div v-if="settings.label" class="nnz-chip">{{ settings.label }}</div>
    <div v-if="remainingMs > 0" class="nnz-title time">{{ clockText(remainingMs) }}</div>
    <div v-else class="nnz-title nnz-accent-text done">{{ settings.onCompleteText || '00:00' }}</div>
  </div>
</template>

<style scoped>
.nnz-countdown {
  min-width: 19.938rem;
  text-align: center;
  pointer-events: none;
}
.time {
  font-size: 4.712rem;
  font-variant-numeric: tabular-nums;
  line-height: 1;
}
.done {
  font-size: 2.9rem;
  line-height: 1.2;
}
</style>
