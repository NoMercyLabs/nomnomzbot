<!--
  Shoutout clip
  Plays a random clip of the channel you shouted out with !soclip, with credit to the viewer who made it.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .credit and change the font-size.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { onMounted, onUnmounted, ref } from 'vue';

// The page itself applies the theme and layout settings: the style part reads them as --nnz-inset-* and the rem size.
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
  volume: field.number(100, {
    label: 'Clip volume (%)',
    help: 'How loud the clip plays. 0 is silent.',
    section: 'Content',
    min: 0,
    max: 100,
    step: 5,
  }),
  showTitle: field.toggle(true, {
    label: 'Show the clip title',
    section: 'Content',
  }),
  showCreator: field.toggle(true, {
    label: 'Show who made the clip',
    help: 'Credits the viewer who clipped it.',
    section: 'Content',
  }),
  creditPrefix: field.text('Clipped by', {
    label: 'Text before the clipper name',
    help: 'Shown in front of the name of the viewer who clipped it.',
    section: 'Content',
  }),
});

type ClipPlay = NnzWidgetEventMap['shoutout_clip_play'];

interface ClipItem {
  id: string;
  title: string;
  url: string;
}

/** The NoMercy video player. The bot serves it, and it picks the best quality the clip has. */
interface ClipPlayer {
  addPlugin(plugin: object, options: object): ClipPlayer;
  setup(config: { playlist: ClipItem[] }): ClipPlayer;
  on(event: string, handler: () => void): void;
  queue(items: ClipItem[]): void;
  playItem(index: number): void;
  play(): Promise<void>;
  stop(): Promise<void>;
  volume(level: number): Promise<void>;
}

interface ClipPlayerModule {
  nmplayer(containerId: string): ClipPlayer;
  TwitchPlugin: object;
}

interface PlayerWindow extends Window {
  NomNomzPlayer?: ClipPlayerModule;
}

const CLIP_SCRIPT_URL = '/vendor/nomercy-player.js';
const CLIP_URL_BASE = 'https://clips.twitch.tv/';
const CLIP_CONTAINER_ID = 'nnz-shoutout-clip-player';
const CLIP_START_TIMEOUT_MS = 20_000;

const page: PlayerWindow = window;
const title = ref('');
const creator = ref('');
const visible = ref(false);

let clipPlayer: ClipPlayer | undefined;
let clipModule: Promise<ClipPlayerModule> | undefined;
/** Goes up with each play, so a slow older load knows it is too late. */
let playCount = 0;
/** False while one clip makes way for the next, so the old clip's events are ignored. */
let armed = false;
let everLoaded = false;
let firstPlayPending = false;

/** A stopped player may refuse. The next clip fixes it. */
function quiet(action: Promise<boolean | void> | undefined): void {
  action?.catch(() => {});
}

/** Adds the player script to the page and gives what the script put there. */
function loadClipModule(): Promise<ClipPlayerModule> {
  clipModule ??= new Promise<ClipPlayerModule>((resolve, reject) => {
    function fail(reason: Error): void {
      clipModule = undefined;
      reject(reason);
    }

    function useModule(): void {
      if (page.NomNomzPlayer) {
        resolve(page.NomNomzPlayer);
      } else {
        fail(new Error('The clip player script did not define the player'));
      }
    }

    if (page.NomNomzPlayer) {
      useModule();

      return;
    }

    const script = document.createElement('script');

    script.src = CLIP_SCRIPT_URL;
    script.onload = useModule;
    script.onerror = () => fail(new Error('The clip player script did not load'));
    document.head.append(script);
  });

  return clipModule;
}

function whenArmed(handler: () => void): () => void {
  return () => {
    if (armed) {
      handler();
    }
  };
}

function show(): void {
  visible.value = true;
}

function hide(): void {
  armed = false;
  visible.value = false;
  title.value = '';
  creator.value = '';
}

/** A new player only loads its first clip, so that one is played once it can. */
function playFirstClip(): void {
  if (!firstPlayPending) return;

  firstPlayPending = false;
  quiet(clipPlayer?.play());
}

async function ensureClipPlayer(): Promise<ClipPlayer> {
  if (clipPlayer)
    return clipPlayer;

  const { nmplayer, TwitchPlugin } = await loadClipModule();
  const created = nmplayer(CLIP_CONTAINER_ID)
    .addPlugin(TwitchPlugin, {})
    .setup({ playlist: [] });

  created.on('canplay', playFirstClip);
  created.on('playing', whenArmed(show));
  created.on('ended', whenArmed(hide));
  created.on('error', whenArmed(hide));
  clipPlayer = created;

  return created;
}

async function startClip(clip: ClipPlay, playNumber: number): Promise<void> {
  const player = await ensureClipPlayer();

  if (playNumber !== playCount) return;

  await player.stop();

  if (playNumber !== playCount) return;

  title.value = clip.title;
  creator.value = clip.creatorName;

  player.queue([{
    id: `${clip.clipId}:${playNumber}`,
    title: clip.title,
    url: CLIP_URL_BASE + encodeURIComponent(clip.clipId),
  }]);

  armed = true;
  await player.volume(settings.volume);
  firstPlayPending = !everLoaded;
  everLoaded = true;
  player.playItem(0);

  window.setTimeout(() => {
    if (playNumber === playCount && !visible.value) {
      hide();
    }
  }, CLIP_START_TIMEOUT_MS);
}

async function onPlay(clip: ClipPlay): Promise<void> {
  playCount += 1;
  armed = false;

  const playNumber = playCount;

  try {
    await startClip(clip, playNumber);
  } catch (error) {
    console.error('[shoutout_clip]', error);

    if (playNumber === playCount) {
      hide();
    }
  }
}

onMounted(() => {
  NomNomz.on('shoutout_clip_play', onPlay);
});

onUnmounted(() => {
  NomNomz.off('shoutout_clip_play', onPlay);
});
</script>

<template>
  <div
    class="nnz-widget nnz-card nnz-placed nnz-shoutoutclip"
    :class="{ 'is-hidden': !visible }"
    :data-anchor="settings.anchor"
  >
    <div class="frame">
      <div id="nnz-shoutout-clip-player" class="player" />
    </div>
    <div v-if="settings.showTitle && title" class="nnz-title clip-title">{{ title }}</div>
    <div v-if="settings.showCreator && creator" class="credit">{{ settings.creditPrefix }} {{ creator }}</div>
  </div>
</template>

<style scoped>
/* The widest card whose 16:9 video still leaves room for the title and credit lines under it. */
.nnz-shoutoutclip {
  width: min(
    calc(100vw - var(--nnz-inset-left) - var(--nnz-inset-right)),
    calc((100vh - 9rem) * 16 / 9)
  );
  display: flex;
  flex-direction: column;
  gap: 0.725rem;
  pointer-events: none;
}
/* Hidden, not display:none, so the player keeps loading while the card is not shown. */
.is-hidden {
  visibility: hidden;
}
.frame {
  flex: none;
  width: 100%;
  aspect-ratio: 16 / 9;
  border-radius: var(--nnz-radius-inner);
  overflow: hidden;
  background: #000; /* theme-exempt: a video's black letterbox */
}
.player {
  width: 100%;
  height: 100%;
  border: 0;
  display: block;
}
.player :deep(video) {
  width: 100%;
  height: 100%;
  object-fit: contain;
}
.clip-title {
  font-size: 1.5rem;
  line-height: 1.2;
}
.credit {
  font-size: 1.1rem;
  opacity: 0.8;
}
</style>
