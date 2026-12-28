<!--
  Top cheerers
  The biggest cheerers by bits, highest first.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .nnz-top-cheerers and change width from 27.188rem to 45.3rem.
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
  anchor: field.select('top-right', {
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
  count: field.number(5, {
    label: 'Cheerers shown',
    section: 'Content',
    min: 1,
    max: 50,
    step: 1,
  }),
  title: field.text('Top cheerers', {
    label: 'Title',
    section: 'Content',
  }),
  range: field.select('stream', {
    stream: 'This stream',
    sinceReset: 'Since the last reset',
  }, {
    label: 'Cheers counted',
    section: 'Content',
  }),
  resetAt: field.text('', {
    label: 'Last reset',
    help: 'The board counts the Twitch bits stored for this channel from this date and time (for example 2026-10-01). Used by "Since the last reset". Leave it empty to count all time.',
    section: 'Content',
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

const totals = ref(new Map<string, number>());

const board = computed(() => [...totals.value]
  .map(([user, bits]) => ({ user, bits }))
  .sort((one, other) => other.bits - one.bits));
const shown = computed(() => board.value.slice(0, Math.max(1, settings.count)));
const emptyRows = computed(() => Math.max(0, settings.count - Math.max(1, shown.value.length)));

/**
 * A test from the dashboard never counts on the real board.
 * A Kick gift and a Super Chat come in as a cheer too, but they are not bits. No platform means Twitch.
 */
function onCheer(cheer: NnzWidgetEventMap['cheer'], _type: string, meta?: NnzEventMeta): void {
  if ((cheer.provider || 'twitch') !== 'twitch') return;

  const user = cheer.displayName;

  if (meta?.test || !user || !(cheer.bits > 0)) return;

  if (cheer.leaderboardHidden) {
    totals.value.delete(user);

    return;
  }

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
  <div class="nnz-widget nnz-card nnz-placed nnz-top-cheerers" :data-anchor="settings.anchor">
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
  width: 27.188rem;
}
</style>
