<!--
  Socials
  Your social accounts, one at a time.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .handle and change font-size from 1.813rem to 3.625rem.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, onUnmounted, ref, watch } from 'vue';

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
  handles: field.json<({ label?: string; handle?: string } | null)[]>([], {
    label: 'Handles',
    help: 'The social accounts to rotate, as a JSON array of { label, handle } objects, for example [{"label":"Twitter","handle":"@you"}]. An entry with a blank handle is dropped.',
    section: 'Content',
  }),
  rotateMs: field.number(8000, {
    label: 'Rotate interval (ms)',
    section: 'Behavior',
    min: 0,
    step: 500,
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

const SHORTEST_TURN_MS = 1500;
const DEFAULT_TURN_MS = 8000;

const turn = ref(0);
let rotator: number | undefined;

const accounts = computed(() => settings.handles
  .map((account) => ({ label: account?.label ?? '', handle: account?.handle ?? '' }))
  .filter((account) => account.handle));
const current = computed(() => accounts.value[turn.value % accounts.value.length]);

function next(): void {
  turn.value += 1;
}

function restart(): void {
  const turnMs = settings.rotateMs || DEFAULT_TURN_MS;

  window.clearInterval(rotator);
  turn.value = 0;
  rotator = window.setInterval(next, Math.max(SHORTEST_TURN_MS, turnMs));
}

watch([accounts, () => settings.rotateMs], restart, { immediate: true });

onUnmounted(() => {
  window.clearInterval(rotator);
});
</script>

<template>
  <div class="nnz-widget nnz-placed nnz-socials" :data-anchor="settings.anchor">
    <Transition name="nnz" mode="out-in">
      <div v-if="current" :key="current.label + current.handle" class="nnz-pill nnz-tilt">
        <span v-if="current.label" class="nnz-chip label">{{ current.label }}</span>
        <span class="nnz-title handle">{{ current.handle }}</span>
      </div>
    </Transition>
  </div>
</template>

<style scoped>
/* The label fills the pill's height, so its corner keeps the same gap above, below and on the left. */
.label {
  align-self: stretch;
  display: grid;
  place-items: center;
  margin-bottom: 0;
}
.handle {
  font-size: 1.813rem;
  white-space: nowrap;
}
</style>
