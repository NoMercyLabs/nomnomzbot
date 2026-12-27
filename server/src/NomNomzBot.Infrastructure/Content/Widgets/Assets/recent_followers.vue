<!--
  Recent followers
  The most recent followers, newest on top.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .panel and change width from 27.188rem to 45.3rem.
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
  anchor: field.select('top-left', {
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
    label: 'Followers shown',
    section: 'Content',
    min: 1,
    max: 50,
    step: 1,
  }),
  title: field.text('Recent followers', {
    label: 'Title',
    section: 'Content',
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

interface Follower {
  name: string;
  /** When the follow happened, in milliseconds since 1970. */
  cameInAt: number;
}

/** A raid comes in before its lockdown starts. The bot leaves out the same minute after a reload. */
const RAID_LEAD_MS = 60_000;

const followers = ref<Follower[]>([]);

const shown = computed(() => followers.value.slice(0, Math.max(1, settings.count)));
const emptyRows = computed(() => Math.max(0, settings.count - Math.max(1, shown.value.length)));

/** A test from the dashboard never joins the real list. */
function onFollow(follow: NnzWidgetEventMap['follow'], _type: string, meta?: NnzEventMeta): void {
  const name = follow.displayName;

  if (meta?.test || !name) return;

  const cameInAt = meta?.occurredAt
    ? Date.parse(meta.occurredAt)
    : Date.now();
  const others = followers.value.filter((other) => other.name !== name);

  followers.value = [{ name, cameInAt }, ...others];
}

/** A lockdown started: the names of the last minute can be from the raid, so they go. Older ones stay. */
function onRetract(data: NnzWidgetEventMap['retract']): void {
  if (data?.reason !== 'lockdown') return;

  const raidStart = Date.now() - RAID_LEAD_MS;

  followers.value = followers.value.filter((follower) => follower.cameInAt < raidStart);
}

onMounted(() => {
  NomNomz.on('follow', onFollow);
  NomNomz.on('retract', onRetract);
});

onUnmounted(() => {
  NomNomz.off('retract', onRetract);
  NomNomz.off('follow', onFollow);
});
</script>

<template>
  <div class="nnz-widget nnz-card nnz-placed panel" :data-anchor="settings.anchor">
    <div class="nnz-chip">{{ settings.title }}</div>
    <div>
      <div v-for="({ name }, i) in shown" :key="name" class="nnz-row" :class="{ 'is-first': i === 0 }">
        <span class="nnz-num">{{ i + 1 }}</span>
        <span class="nnz-grow">{{ name }}</span>
      </div>
      <div v-if="shown.length === 0" class="nnz-row nnz-sub">Nobody yet. Be the first.</div>
      <div v-for="row in emptyRows" :key="`pad${row}`" class="nnz-row nnz-pad" aria-hidden="true"><span class="nnz-grow">&nbsp;</span></div>
    </div>
  </div>
</template>

<style scoped>
.panel {
  width: 27.188rem;
}
</style>
