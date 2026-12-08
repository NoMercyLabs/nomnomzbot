<!--
  Countdown timer
  A countdown to a date and time, or for a fixed length. A target wins over a length.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .time and change font-size from 52px to 96px.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { onMounted, onUnmounted, ref, watch } from 'vue';

const settings = NomNomz.defineSettings({
  target: field.text('', { section: 'content' }),
  durationMs: field.number(0, {
    section: 'content',
    min: 0,
    step: 1000,
  }),
  label: field.text('Starting soon', { section: 'content' }),
  onCompleteText: field.text('', { section: 'content' }),
  accentColor: field.color('', { section: 'appearance' }),
});
const shared = NomNomz.settings;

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

  return settings.durationMs > 0
    ? Date.now() + settings.durationMs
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
watch(() => [settings.target, settings.durationMs], start, { immediate: true });

onMounted(() => {
  ticker = window.setInterval(update, TICK_MS);
});

onUnmounted(() => {
  window.clearInterval(ticker);
});
</script>

<template>
  <div v-if="remainingMs >= 0" class="nnz-widget nnz-card nnz-enter nnz-placed nnz-countdown" :data-anchor="shared.anchor">
    <div v-if="settings.label" class="nnz-chip">{{ settings.label }}</div>
    <div v-if="remainingMs > 0" class="nnz-title time">{{ clockText(remainingMs) }}</div>
    <div v-else class="nnz-title nnz-accent-text done">{{ settings.onCompleteText || '00:00' }}</div>
  </div>
</template>

<style scoped>
.nnz-countdown {
  min-width: 220px;
  text-align: center;
  pointer-events: none;
}
.time {
  font-size: 52px;
  font-variant-numeric: tabular-nums;
  line-height: 1;
}
.done {
  font-size: 32px;
  line-height: 1.2;
}
</style>
