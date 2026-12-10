<!--
  Custom data
  The live value of a custom data source, as a number, a gauge or a text. A heart rate, for example.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .value and change font-size from 3.444rem to 6.5rem.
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
  anchor: field.select('bottom-right', {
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
  source: field.text('heartrate', {
    label: 'Source',
    help: 'The custom data source key, e.g. heartrate.',
    section: 'Data',
  }),
  field: field.text('bpm', {
    label: 'Field',
    help: 'The field within the source, e.g. bpm.',
    section: 'Data',
  }),
  render: field.select('number', {
    number: 'Number',
    gauge: 'Gauge',
    text: 'Text',
  }, {
    label: 'Render as',
    section: 'Appearance',
  }),
  label: field.text('', {
    label: 'Label',
    section: 'Content',
  }),
  min: field.number(0, {
    label: 'Gauge minimum',
    section: 'Data',
  }),
  max: field.number(200, {
    label: 'Gauge maximum',
    section: 'Data',
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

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
  <div class="nnz-widget nnz-card nnz-placed nnz-customdata" :data-anchor="settings.anchor">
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
  min-width: 14.5rem;
  text-align: center;
  pointer-events: none;
}
.value {
  font-size: 3.444rem;
  line-height: 1;
  font-variant-numeric: tabular-nums;
}
.value.text {
  font-size: 1.813rem;
  line-height: 1.3;
  word-break: break-word;
}
.gauge .value {
  margin-bottom: 0.725rem;
}
.bounds {
  display: flex;
  justify-content: space-between;
  margin-top: 0.362rem;
  font-size: 1.087rem;
  font-variant-numeric: tabular-nums;
}
</style>
