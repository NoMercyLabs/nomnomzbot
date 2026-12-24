<!--
  Song request queue
  The song requests that play next. Hidden while the queue is empty.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .nnz-row and change min-height from 3.262rem to 5.8rem.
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
  count: field.number(5, {
    label: 'Items shown',
    section: 'Content',
    min: 1,
    max: 50,
    step: 1,
  }),
  showPosition: field.toggle(true, {
    label: 'Show the place in line (#1)',
    section: 'Content',
  }),
  showCode: field.toggle(true, {
    label: 'Show the request code',
    section: 'Content',
  }),
  showRequester: field.toggle(true, {
    label: 'Show requester',
    section: 'Content',
  }),
  showDuration: field.toggle(true, {
    label: 'Show duration',
    section: 'Content',
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

const TEST_SHOW_MS = 8000;

const songs = ref<NnzSongRequestQueueSnapshotItem[]>([]);
const testSongs = ref<NnzSongRequestQueueSnapshotItem[]>();
let testTimer: number | undefined;

const maxHeightStyle = computed(() =>
  settings.maxHeight > 0
    ? { maxHeight: `${settings.maxHeight}px`, overflowY: 'hidden' as const }
    : {});
const shown = computed(() => testSongs.value ?? songs.value);

/** Empty rows keep the card at one height while songs come and go. */
const emptyRows = computed(() => Math.max(0, settings.count - shown.value.length));

function timeText(seconds: number): string {
  const whole = Math.floor(seconds);
  const rest = String(whole % 60).padStart(2, '0');

  return `${Math.floor(whole / 60)}:${rest}`;
}

function endTest(): void {
  testSongs.value = undefined;
}

/** A test from the dashboard shows for a short time, then the real queue comes back. */
function onQueue(queue: NnzWidgetEventMap['sr_queue'], _type: string, meta?: NnzEventMeta): void {
  const named = (queue.items ?? []).filter((song) => song.title);

  if (!meta?.test) {
    songs.value = named;

    return;
  }

  testSongs.value = named;
  window.clearTimeout(testTimer);
  testTimer = window.setTimeout(endTest, TEST_SHOW_MS);
}

/** A leaving row keeps its place and size while it slides out, so the rows under it can glide up at once. */
function pinLeaving(element: Element): void {
  const row = element as HTMLElement;

  row.style.top = `${row.offsetTop}px`;
  row.style.left = `${row.offsetLeft}px`;
  row.style.width = `${row.offsetWidth}px`;
}

onMounted(() => {
  NomNomz.on('sr_queue', onQueue);
});

onUnmounted(() => {
  window.clearTimeout(testTimer);
  NomNomz.off('sr_queue', onQueue);
});
</script>

<template>
  <Transition name="nnz">
    <div v-if="shown.length" class="nnz-widget nnz-card nnz-placed nnz-srqueue" :data-anchor="settings.anchor" :style="maxHeightStyle">
      <div class="nnz-chip">Up Next</div>
      <!-- Keyed by song: a played song slides out, the rest glide up, a new request eases in at the end. -->
      <TransitionGroup name="song" @before-leave="pinLeaving">
        <div v-for="(song, i) in shown.slice(0, settings.count)" :key="song.code || `${song.number}-${song.title}`" class="nnz-row" :class="{ 'is-first': i === 0 }">
          <span v-if="settings.showPosition" class="nnz-num">#{{ song.number || 0 }}</span>
          <span v-if="settings.showCode && song.code" class="code" title="Say this code to name this request, e.g. !wrongsong">{{ song.code }}</span>
          <span class="nnz-grow">{{ song.title }}</span>
          <span v-if="settings.showRequester && song.requestedBy" class="nnz-end req">{{ song.requestedBy }}</span>
          <span v-if="settings.showDuration && song.durationSec > 0" class="nnz-end dur">{{ timeText(song.durationSec) }}</span>
        </div>
      </TransitionGroup>
      <div v-for="row in emptyRows" :key="`pad${row}`" class="nnz-row nnz-pad" aria-hidden="true"><span class="nnz-grow">&nbsp;</span></div>
    </div>
  </Transition>
</template>

<style scoped>
/* As wide as the Now Playing card (38.5rem), so the two stack as one column. The width follows the size setting
   through the rem and never passes the room the source has. */
.nnz-srqueue {
  width: min(38.5rem, calc(100vw - var(--nnz-inset-left) - var(--nnz-inset-right)));
}
/* The margins are the free space around the card: the theme's shadow sits inside them, and a margin smaller than
   the shadow is raised to it so the shadow is never cut off. */
.nnz-placed.nnz-srqueue {
  --reach: var(--nnz-shadow-reach);
  --nnz-mt: max(var(--nnz-m-top, var(--nnz-edge)), var(--reach));
  --nnz-mr: max(var(--nnz-m-right, var(--nnz-edge)), var(--reach));
  --nnz-mb: max(var(--nnz-m-bottom, var(--nnz-edge)), var(--reach));
  --nnz-ml: max(var(--nnz-m-left, var(--nnz-edge)), var(--reach));
  --nnz-inset: max(var(--nnz-edge), var(--reach));
  --nnz-inset-top: var(--nnz-mt);
  --nnz-inset-right: var(--nnz-mr);
  --nnz-inset-bottom: var(--nnz-mb);
  --nnz-inset-left: var(--nnz-ml);
}
/* Every row, empty or filled, is as tall as the number badge row, so the card keeps one height as songs come. */
.nnz-srqueue .nnz-row {
  min-height: 3.262rem;
  box-sizing: border-box;
}
.code {
  flex: none;
  font-size: 1.087rem;
  font-weight: 800;
  letter-spacing: 0.091rem;
  padding: 0.091rem 0.544rem;
  border-radius: max(0px, calc(var(--nnz-row-radius) - var(--nnz-row-pad)));
  color: var(--nnz-text);
  background: var(--nnz-track);
}
.req {
  max-width: 30%;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
.dur {
  font-variant-numeric: tabular-nums;
}
/* The queue moves on one soft curve, slow enough to follow: rows glide, a played song slides out to the left and
   fades, a new request rises in from below. */
.song-move,
.song-enter-active {
  transition:
    transform 600ms cubic-bezier(0.22, 1, 0.36, 1),
    opacity 450ms ease;
}
.song-leave-active {
  position: absolute;
  transition:
    transform 450ms cubic-bezier(0.55, 0, 0.8, 0.4),
    opacity 450ms ease;
}
.song-enter-from {
  opacity: 0;
  transform: translateY(60%);
}
.song-leave-to {
  opacity: 0;
  transform: translateX(-30%);
}
@media (prefers-reduced-motion: reduce) {
  .song-move,
  .song-enter-active,
  .song-leave-active {
    transition: none;
  }
}
</style>
