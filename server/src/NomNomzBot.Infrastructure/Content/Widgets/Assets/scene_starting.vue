<!--
  Starting Soon
  A full-screen scene for before the stream, with a countdown to your start time or for a number of minutes.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .clock and change font-size from 9rem to 12rem.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { onMounted, onUnmounted, ref, watch } from 'vue';

// The full-screen look (.nnz-scene) comes from the theme; the style part here only holds what is special to this scene.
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
  line: field.text('Starting soon', {
    label: 'Big line',
    section: 'Content',
  }),
  note: field.text('Grab a snack and say hi in chat.', {
    label: 'Small line',
    help: 'Leave it empty to hide it.',
    section: 'Content',
  }),
  startTime: field.text('', {
    label: 'Start time',
    help: 'The time you go live on the computer that runs OBS, such as 20:00. Leave it empty to count the minutes below.',
    section: 'Content',
  }),
  minutes: field.number(5, {
    label: 'Minutes to count down',
    help: 'Starts again each time this scene goes on screen. 0 shows no countdown.',
    section: 'Content',
    min: 0,
    max: 600,
    step: 1,
  }),
  doneText: field.text('Any moment now', {
    label: 'Text when the time is up',
    section: 'Content',
  }),
  fillScreen: field.toggle(true, {
    label: 'Fill the background',
    help: 'Turn it off to show your own video or picture from OBS behind the card.',
    section: 'Appearance',
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

const TICK_MS = 250;
const MINUTE_MS = 60_000;
const HOUR_MS = 60 * MINUTE_MS;
const DAY_MS = 24 * HOUR_MS;
/** A start time that passed less than this ago means you are late; longer ago means tomorrow. */
const LATE_MS = 3 * HOUR_MS;

const leftMs = ref<number | null>(null);
let endAt: number | null = null;
let ticker: number | undefined;

function momentOf(time: string): number | null {
  const [, hours, minutes] = /^\s*([01]?\d|2[0-3]):([0-5]\d)\s*$/.exec(time) ?? [];

  if (!hours || !minutes)
    return null;

  const moment = new Date();

  moment.setHours(Number(hours), Number(minutes), 0, 0);
  const ahead = moment.getTime() - Date.now();

  if (ahead < -LATE_MS) {
    moment.setDate(moment.getDate() + 1);
  } else if (ahead > DAY_MS - LATE_MS) {
    moment.setDate(moment.getDate() - 1);
  }

  return moment.getTime();
}

function clockText(ms: number): string {
  const wholeMs = Math.ceil(ms / 1000) * 1000;
  const clock = new Date(wholeMs).toISOString();

  return wholeMs >= HOUR_MS
    ? clock.slice(11, 19)
    : clock.slice(14, 19);
}

function update(): void {
  leftMs.value = endAt === null
    ? null
    : Math.max(0, endAt - Date.now());
}

function start(): void {
  const counted = settings.minutes > 0
    ? Date.now() + settings.minutes * MINUTE_MS
    : null;

  endAt = momentOf(settings.startTime) ?? counted;
  update();
}

// OBS says when this scene goes on screen, so the minutes count from there and not from when OBS opened.
function onActiveChanged(event: Event): void {
  if ((event as CustomEvent<{ active: boolean }>).detail.active) {
    start();
  }
}

// Only a new time starts the countdown again, not a new text.
watch(() => [settings.startTime, settings.minutes], start, { immediate: true });

onMounted(() => {
  ticker = window.setInterval(update, TICK_MS);
  window.addEventListener('obsSourceActiveChanged', onActiveChanged);
});

onUnmounted(() => {
  window.clearInterval(ticker);
  window.removeEventListener('obsSourceActiveChanged', onActiveChanged);
});
</script>

<template>
  <div class="nnz-widget nnz-scene" :class="{ 'is-filled': settings.fillScreen }" :data-anchor="settings.anchor">
    <div class="nnz-card nnz-tilt nnz-enter nnz-scene-card">
      <div v-if="settings.line" class="nnz-title nnz-scene-line" :data-long="settings.line.length > 60 || undefined">{{ settings.line }}</div>
      <div v-if="leftMs" class="nnz-title nnz-accent-text clock">{{ clockText(leftMs) }}</div>
      <div v-else-if="leftMs === 0 && settings.doneText" class="nnz-title nnz-accent-text nnz-scene-line done">{{ settings.doneText }}</div>
      <div v-if="settings.note" class="nnz-sub nnz-scene-note">{{ settings.note }}</div>
    </div>
  </div>
</template>

<style scoped>
.clock {
  font-size: 9rem;
  font-variant-numeric: tabular-nums;
  line-height: 1;
}
.done {
  font-size: 4rem;
}
</style>
