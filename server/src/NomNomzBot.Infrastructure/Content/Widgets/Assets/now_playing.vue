<!--
  Now playing
  The song that plays now, with its cover, the requester and how far it is. Hidden while nothing plays.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .nnz-nowplaying and change width from 616px to 900px.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, useTemplateRef, watch } from 'vue';

// The page itself applies the theme and layout settings: the style part reads them as --nnz-edge, --nnz-scale and --nnz-m-top.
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
  anchor: field.select('bottom-left', {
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
  layout: field.select('pill', {
    pill: 'Pill',
    card: 'Card',
  }, {
    label: 'Layout',
    section: 'Appearance',
  }),
  showArt: field.toggle(true, {
    label: 'Show album art',
    section: 'Content',
  }),
  showProgressBar: field.toggle(true, {
    label: 'Show progress bar',
    section: 'Content',
  }),
  provider: field.text('', {
    label: 'Provider filter',
    help: 'Blank shows any; e.g. spotify.',
    section: 'Content',
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

type NowPlaying = NnzWidgetEventMap['music.nowPlaying'];
type TrackSaved = NnzWidgetEventMap['track_saved_changed'];

const TICK_MS = 100;
const HEART_MS = 1600;
/** A test from the dashboard shows this long, then the real song comes back. */
const PREVIEW_MS = 8000;
const MARQUEE_DELAY_MS = 300;
const MARQUEE_PIXELS_PER_SECOND = 30;
/** The title moves from 18% to 70% of one round; the rest is the fades and the two holds. */
const MARQUEE_MOVE_SHARE = 0.52;
const SHORTEST_MARQUEE_SECONDS = 8;

const isPlaying = ref(false);
const track = ref('');
const artist = ref('');
const artUrl = ref('');
/** Empty when the streamer started the song. */
const requestedBy = ref('');
const durationMs = ref(0);
const progressMs = ref(0);
const artSize = ref(0);
const heartPulse = ref(false);
const heartIsSaved = ref(false);
const titleElement = useTemplateRef('titleElement');
const marqueeElement = useTemplateRef('marqueeElement');
const artElement = useTemplateRef('artElement');
let heartTimer: number | undefined;
let tickTimer: number | undefined;
let previewTimer: number | undefined;
let baseProgressMs = 0;
let baseAtMs = 0;

const progressPercent = computed(() =>
  durationMs.value
    ? Math.min((progressMs.value / durationMs.value) * 100, 100)
    : 0);

// The cover is a square as tall as the text: CSS sets its height, and this copies the height to its width.
// It waits a frame, because a resize inside the callback is a "ResizeObserver loop" error.
const artObserver = new ResizeObserver(([entry]) => {
  const size = entry?.borderBoxSize[0]?.blockSize ?? 0;

  requestAnimationFrame(() => {
    artSize.value = size;
  });
});

function sized(url: string, width: number): string {
  return NomNomz.image(url, width);
}

function stopTicking(): void {
  window.clearInterval(tickTimer);
}

/** Reads the clock, because OBS calls a hidden source late. The bar stops at the end of the song. */
function tick(): void {
  const elapsed = performance.now() - baseAtMs;
  const next = baseProgressMs + elapsed;

  if (durationMs.value > 0 && next >= durationMs.value) {
    progressMs.value = durationMs.value;
    stopTicking();

    return;
  }

  progressMs.value = next;
}

function startTicking(): void {
  baseProgressMs = progressMs.value;
  baseAtMs = performance.now();
  tickTimer = window.setInterval(tick, TICK_MS);
}

/** Only a title that is too long moves. Layout widths, because the move happens before the theme's zoom. */
function moveLongTitle(): void {
  const title = titleElement.value;
  const text = marqueeElement.value;

  if (!title || !text) return;

  text.classList.remove('animate-marquee');
  text.style.removeProperty('--marquee-distance');
  text.style.removeProperty('--marquee-duration');

  const textWidth = text.offsetWidth;
  const containerWidth = title.clientWidth;
  const overflow = textWidth - containerWidth;

  if (overflow <= 0) return;

  const seconds = overflow / MARQUEE_PIXELS_PER_SECOND / MARQUEE_MOVE_SHARE;

  text.style.setProperty('--marquee-distance', `-${overflow}px`);
  text.style.setProperty('--marquee-duration', `${Math.max(SHORTEST_MARQUEE_SECONDS, seconds)}s`);
  // Reading the size makes the browser start the animation again for the new song.
  text.getBoundingClientRect();
  text.classList.add('animate-marquee');
}

function showTrack(data: NowPlaying): void {
  if (settings.provider && data.engine && data.engine !== settings.provider) return;

  isPlaying.value = data.isPlaying;
  track.value = data.title || '';
  artist.value = data.artists?.join(', ') || '';
  artUrl.value = data.albumArtUrl || '';
  requestedBy.value = data.requestedBy || '';
  durationMs.value = Number(data.durationMs) || 0;
  progressMs.value = Number(data.progressMs) || 0;
  stopTicking();

  if (isPlaying.value) {
    startTicking();
  }

  window.setTimeout(moveLongTitle, MARQUEE_DELAY_MS);
}

/** A source that just loaded shows the song at once. When this fails, the next event brings it. */
async function loadCurrentTrack(): Promise<void> {
  const current = await NomNomz.data.nowPlaying().catch(() => null);

  if (current) {
    showTrack(current);
  }
}

function onNowPlaying(data: NowPlaying, _type?: string, meta?: NnzEventMeta): void {
  window.clearTimeout(previewTimer);

  if (meta?.test) {
    previewTimer = window.setTimeout(loadCurrentTrack, PREVIEW_MS);
  }

  showTrack(data);
}

function hideHeart(): void {
  heartPulse.value = false;
}

function onTrackSaved(data: TrackSaved): void {
  heartIsSaved.value = data.isSaved;
  heartPulse.value = true;
  window.clearTimeout(heartTimer);
  heartTimer = window.setTimeout(hideHeart, HEART_MS);
}

watch(artElement, (element) => {
  artObserver.disconnect();

  if (element) {
    artObserver.observe(element);
  }
}, { flush: 'post' });

onMounted(() => {
  loadCurrentTrack();
  NomNomz.on('music.nowPlaying', onNowPlaying);
  NomNomz.on('track_saved_changed', onTrackSaved);
});

onUnmounted(() => {
  stopTicking();
  artObserver.disconnect();
  window.clearTimeout(previewTimer);
  window.clearTimeout(heartTimer);
  NomNomz.off('music.nowPlaying', onNowPlaying);
  NomNomz.off('track_saved_changed', onTrackSaved);
});
</script>

<template>
  <Transition name="nnz">
    <div
      v-if="isPlaying && track"
      class="nnz-widget nnz-placed nnz-nowplaying"
      :class="`layout-${settings.layout}`"
      :data-anchor="settings.anchor"
    >
      <div class="box" :class="settings.layout === 'card' ? 'nnz-card' : 'nnz-pill'">
        <!-- The frame keeps its size without a picture: a missing or broken cover shows the note in it. -->
        <span v-if="settings.showArt" ref="artElement" class="nnz-avatar art" :style="{ width: `${artSize}px` }">
          <img v-if="artUrl"
               class="art-img"
               :src="sized(artUrl, 96)"
               alt=""
               @error="artUrl = ''"
          >
          <span v-else class="note nnz-accent-text">&#9835;</span>
        </span>
        <span v-else class="note nnz-accent-text">&#9835;</span>
        <!-- The sizer holds the height of every row, so the box never changes size between songs; the shown rows
             spread evenly over that height, so a song with no requester leaves no hole. -->
        <div class="meta">
          <div class="sizer" aria-hidden="true">
            <div class="track">&nbsp;</div>
            <div class="nnz-sub artist">&nbsp;</div>
            <div class="nnz-sub requester">&nbsp;</div>
            <div v-if="settings.showProgressBar" class="nnz-track bar" />
          </div>
          <div class="content">
            <div ref="titleElement" class="track">
              <span ref="marqueeElement" class="track-text">{{ track }}</span>
            </div>
            <div class="nnz-sub artist">{{ artist || ' ' }}</div>
            <div v-if="requestedBy" class="nnz-sub requester">
              Requested by
              <span class="requester-name">{{ requestedBy || ' ' }}</span>
            </div>
            <div v-if="settings.showProgressBar" class="nnz-track bar">
              <div class="nnz-fill" :style="{ width: `${progressPercent}%` }" />
            </div>
          </div>
        </div>
      </div>
      <span
        v-if="heartPulse"
        class="nnz-num heart"
        :class="heartIsSaved ? 'heart-saved' : 'heart-unsaved'"
      >&#10084;</span>
    </div>
  </Transition>
</template>

<style scoped>
/* The box keeps one width whatever the title length, so it never jumps between songs; the anchor puts it in its corner. */
.nnz-placed.nnz-nowplaying {
  /* The zoomed box inside carries the shadow, so its reach is zoomed too. The margins are the free space around
     the card: the shadow sits inside them, and a margin smaller than the shadow is raised to it. */
  --reach: calc(var(--nnz-shadow-reach) * var(--nnz-z));
  --nnz-mt: max(var(--nnz-m-top, var(--nnz-edge)), var(--reach));
  --nnz-mr: max(var(--nnz-m-right, var(--nnz-edge)), var(--reach));
  --nnz-mb: max(var(--nnz-m-bottom, var(--nnz-edge)), var(--reach));
  --nnz-ml: max(var(--nnz-m-left, var(--nnz-edge)), var(--reach));
  --nnz-inset: max(var(--nnz-edge), var(--reach));
  --nnz-inset-top: var(--nnz-mt);
  --nnz-inset-right: var(--nnz-mr);
  --nnz-inset-bottom: var(--nnz-mb);
  --nnz-inset-left: var(--nnz-ml);
  /* 616 px at scale 100; the box follows the scale setting and never passes the room the source has. */
  width: min(calc(100% - var(--nnz-ml) - var(--nnz-mr)), calc(616px * var(--nnz-scale)));
}
.box {
  display: flex;
  align-items: stretch;
  gap: var(--nnz-gap);
  /* No width: an auto width fills the slot in every Chromium zoom model; a percentage on a zoomed box does not. */
  box-sizing: border-box;
}
.meta {
  flex: 1;
  align-self: center;
}
.note {
  flex: none;
  align-self: center;
  font-size: 20px;
}
/* The cover stretches to the text block's height; size containment keeps the picture's own size out of that height.
   The left padding matches the top and bottom padding, and the corner sits concentric inside the box's. */
.art {
  align-self: stretch;
  height: auto;
  contain: size;
  display: grid;
  place-items: center;
  overflow: hidden;
}
.art-img {
  width: 100%;
  height: 100%;
  object-fit: cover;
  display: block;
}
.art .note {
  font-size: 28px;
}
.layout-pill .box {
  padding-left: 10px;
}
.layout-pill .art {
  border-radius: max(4px, calc(var(--nnz-radius-pill) - 10px));
}
.layout-card .box {
  padding-left: 12px;
}
.layout-card .art {
  border-radius: max(4px, calc(var(--nnz-radius) - 12px));
}
.meta {
  min-width: 0;
  display: grid;
}
.sizer,
.content {
  grid-area: 1 / 1;
  min-width: 0;
}
.sizer {
  visibility: hidden;
}
.content {
  display: flex;
  flex-direction: column;
  justify-content: space-evenly;
}
.track {
  font-size: 16px;
  font-weight: 800;
  white-space: nowrap;
  overflow: hidden;
}
.track-text {
  display: inline-block;
}
.track-text.animate-marquee {
  animation: nnz-marquee var(--marquee-duration, 8s) linear infinite;
}
/* Cycle: fade in, hold, slow linear move to the end of the line, hold, fade out, reset while invisible, replay. */
@keyframes nnz-marquee {
  0% { transform: translateX(0); opacity: 0; }
  8% { transform: translateX(0); opacity: 1; }
  18% { transform: translateX(0); opacity: 1; }
  70% { transform: translateX(var(--marquee-distance, 0)); opacity: 1; }
  92% { transform: translateX(var(--marquee-distance, 0)); opacity: 1; }
  98% { transform: translateX(var(--marquee-distance, 0)); opacity: 0; }
  100% { transform: translateX(var(--marquee-distance, 0)); opacity: 0; }
}
.artist {
  font-size: 13px;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
.requester {
  font-size: 12px;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
.requester-name {
  font-weight: 800;
}
.bar {
  margin-top: 6px;
  height: 8px;
}
.layout-pill .bar {
  margin-top: 4px;
  height: 5px;
}
.heart {
  position: absolute;
  top: -12px;
  right: -10px;
  font-size: 16px;
  line-height: 1;
  pointer-events: none;
  background: var(--nnz-surface);
  box-shadow: var(--nnz-shadow);
  animation: nnz-heart-pulse 1.6s ease-out forwards;
}
.heart-saved { color: var(--nnz-accent); }
.heart-unsaved {
  color: var(--nnz-muted);
  text-decoration: line-through;
}
@keyframes nnz-heart-pulse {
  0% { transform: scale(0.3); opacity: 0; }
  20% { transform: scale(1.4); opacity: 1; }
  35% { transform: scale(1); opacity: 1; }
  75% { transform: scale(1); opacity: 1; }
  100% { transform: scale(0.8) translateY(-14px); opacity: 0; }
}
</style>
