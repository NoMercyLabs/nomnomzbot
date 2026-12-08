<!--
  Custom data
  The live value of a custom data source, as a number, a gauge or a text. A heart rate, for example.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .value and change font-size from 38px to 72px.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, watch } from 'vue';

const settings = NomNomz.defineSettings({
  source: field.text('heartrate', { section: 'data' }),
  field: field.text('bpm', { section: 'data' }),
  render: field.select('number', ['number', 'gauge', 'text'], { section: 'appearance' }),
  label: field.text('', { section: 'content' }),
  min: field.number(0, { section: 'data' }),
  max: field.number(200, { section: 'data' }),
  accentColor: field.color('', { section: 'appearance' }),
});
const shared = NomNomz.settings;

const raw = ref('');
let boundEvent = '';

const numeric = computed(() => Number(raw.value));

const percent = computed(() => {
  const span = settings.max - settings.min;

  if (span <= 0 || !Number.isFinite(numeric.value))
    return 0;

  const reached = Math.round(((numeric.value - settings.min) / span) * 100);

  return Math.max(0, Math.min(100, reached));
});

const display = computed(() => {
  if (raw.value === '')
    return '—';

  return settings.render === 'number' && Number.isFinite(numeric.value)
    ? String(numeric.value)
    : raw.value;
});

function fieldsOf(value: NnzJsonValue | undefined): { [key: string]: NnzJsonValue } | undefined {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? value
    : undefined;
}

/** The chosen field, or the first one when the event does not have it. */
function valueIn(data: NnzJsonValue): string {
  const event = fieldsOf(data) ?? {};
  const fields = fieldsOf(event.fields) ?? event;

  return String(fields[settings.field] ?? Object.values(fields)[0] ?? '');
}

function onData(data: NnzJsonValue): void {
  raw.value = valueIn(data) || raw.value;
}

function unbind(): void {
  if (boundEvent) {
    NomNomz.off(boundEvent, onData);
  }
}

/** Listens to the chosen source, and lets go of the one before it. */
function bind(): void {
  unbind();
  raw.value = '';
  boundEvent = `custom.${settings.source || 'heartrate'}`;
  NomNomz.on(boundEvent, onData);
}

watch(() => settings.source, bind);

onMounted(bind);

onUnmounted(unbind);
</script>

<template>
  <div class="nnz-widget nnz-card nnz-placed nnz-customdata" :data-anchor="shared.anchor">
    <div v-if="settings.label" class="nnz-chip">{{ settings.label }}</div>
    <div v-if="settings.render === 'gauge'" class="gauge">
      <div class="nnz-title value">{{ display }}</div>
      <div class="nnz-track"><div class="nnz-fill" :style="{ width: `${percent}%` }" /></div>
      <div class="nnz-sub bounds"><span>{{ settings.min }}</span><span>{{ settings.max }}</span></div>
    </div>
    <div v-else class="nnz-title value" :class="{ text: settings.render === 'text' }">{{ display }}</div>
  </div>
</template>

<style scoped>
.nnz-customdata {
  min-width: 160px;
  text-align: center;
  pointer-events: none;
}
.value {
  font-size: 38px;
  line-height: 1;
  font-variant-numeric: tabular-nums;
}
.value.text {
  font-size: 20px;
  line-height: 1.3;
  word-break: break-word;
}
.gauge .value {
  margin-bottom: 8px;
}
.bounds {
  display: flex;
  justify-content: space-between;
  margin-top: 4px;
  font-size: 12px;
  font-variant-numeric: tabular-nums;
}
</style>
