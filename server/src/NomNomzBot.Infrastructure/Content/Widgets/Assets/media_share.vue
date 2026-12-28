<!--
  Media share
  Plays the Twitch clips and YouTube videos your viewers shared and you approved. Hidden while nothing plays.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .nnz-mediashare and change gap from 0.725rem to 3.625rem.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { onMounted, onUnmounted, ref, useTemplateRef, watch } from 'vue';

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
  showTitle: field.toggle(true, {
    label: 'Show title',
    section: 'Content',
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

type Command = NnzWidgetEventMap['media_share_command'];
type PlayerState = 'idle' | 'playing' | 'paused' | 'ended' | 'error';

interface YouTubePlayer {
  loadVideoById(videoId: string): void;
  pauseVideo(): void;
  playVideo(): void;
  stopVideo(): void;
  seekTo(seconds: number, allowSeekAhead: boolean): void;
  getCurrentTime(): number;
  setVolume(volume: number): void;
  unMute(): void;
}

interface YouTubeEvent {
  data: number;
  target: YouTubePlayer;
}

interface YouTubeOptions {
  width: string;
  height: string;
  videoId: string;
  playerVars: Record<string, number>;
  events: {
    onReady: (event: YouTubeEvent) => void;
    onStateChange: (event: YouTubeEvent) => void;
    onError: () => void;
  };
}

interface YouTubeApi {
  Player: new (element: HTMLElement, options: YouTubeOptions) => YouTubePlayer;
}

/** What the YouTube player script puts on the page. */
interface PlayerWindow extends Window {
  YT?: YouTubeApi;
  onYouTubeIframeAPIReady?: () => void;
}

const YOUTUBE_SCRIPT_URL = 'https://www.youtube.com/iframe_api';
const YOUTUBE_STATES: Readonly<Record<number, PlayerState | undefined>> = {
  0: 'ended',
  1: 'playing',
  2: 'paused',
};
const CLIP_CONTAINER_ID = 'nnz-clip-player';
const REPORT_INTERVAL_MS = 2000;
const VIDEO_RATIO = 16 / 9;

const page: PlayerWindow = window;
const title = ref('');
const sourceType = ref('');
const visible = ref(false);
const cardWidth = ref<string>();
const youTubeMount = useTemplateRef('youTubeMount');
const card = useTemplateRef('card');
const frame = useTemplateRef('frame');

let requestId: string | null = null;
let durationSeconds = 0;
let volume = 100;
let state: PlayerState = 'idle';
/** True from the start of a lockdown until the next play or load. */
let held = false;
let reportTimer: number | undefined;

let youTubePlayer: YouTubePlayer | undefined;
let youTubeApi: Promise<YouTubeApi> | undefined;
let youTubeStarting = false;
let youTubePendingId = '';

let clipController: NnzClipController | undefined;
/** Goes up with each clip, so each load gets its own id. */
let clipLoadCount = 0;

// The fit waits a frame: a resize inside the callback is a "ResizeObserver loop" error.
// A page without ResizeObserver (a test page) keeps its first width.
const fitObserver = typeof ResizeObserver === 'undefined'
  ? undefined
  : new ResizeObserver(fitSoon);

function fitSoon(): void {
  requestAnimationFrame(fitCard);
}

function pixels(style: CSSStyleDeclaration, name: string): number {
  return Number.parseFloat(style.getPropertyValue(name)) || 0;
}

/** How many screen pixels one of the element's own pixels takes, with every transform. */
function screenScale(element: HTMLElement): number {
  const ownWidth = pixels(getComputedStyle(element), 'width');

  return ownWidth > 0
    ? element.getBoundingClientRect().width / ownWidth
    : 1;
}

/** Makes the card as wide as it can be with a 16:9 video and its title in view, at the place the style part gives it. */
function fitCard(): void {
  const source = card.value?.parentElement;

  if (!card.value || !frame.value || !source) return;

  const style = getComputedStyle(card.value);
  const cardScale = screenScale(card.value);
  const box = card.value.getBoundingClientRect();
  const video = frame.value.getBoundingClientRect();
  const room = source.getBoundingClientRect();
  // The reach is written in rem but read here as a bare number, so it is a hair under 2px.
  // Reading it right would shrink the centered card that streamers have on screen now.
  const hair = 2 * pixels(style, '--nnz-shadow-reach') * cardScale;
  const aroundX = box.width - video.width;
  const aroundY = box.height - video.height;
  const roomX = Math.min(room.width - hair, pixels(style, '--room-width')) - aroundX;
  const roomY = Math.min(room.height - hair, pixels(style, '--room-height')) - aroundY;
  const videoWidth = Math.max(0, Math.min(roomX, roomY * VIDEO_RATIO));

  cardWidth.value = `${Math.floor((videoWidth + aroundX) / cardScale)}px`;
}

function isClip(): boolean {
  return sourceType.value === 'twitch_clip';
}

/** The player of the item on screen, when that item is a clip. */
function activeClipPlayer(): NnzClipPlayer | undefined {
  return isClip()
    ? clipController?.player()
    : undefined;
}

function positionSeconds(): number {
  if (sourceType.value === 'youtube')
    return youTubePlayer?.getCurrentTime() ?? 0;

  return activeClipPlayer()?.time() ?? 0;
}

function knownDuration(): number {
  const playerSeconds = activeClipPlayer()?.duration() ?? 0;

  return playerSeconds > 0
    ? playerSeconds
    : durationSeconds;
}

/** A stopped player may refuse, and an offline page cannot report. The next command or report fixes both. */
function quiet(action: Promise<boolean | void> | undefined): void {
  action?.catch(() => {});
}

function report(next: PlayerState): void {
  const position = Math.round(positionSeconds());
  const duration = Math.round(knownDuration());
  const level = Math.round(activeClipPlayer()?.volume() ?? volume);

  state = next;
  quiet(NomNomz.reportMediaSharePlayerState(requestId, next, position, duration, level));
}

function reportWhilePlaying(): void {
  if (state === 'playing') {
    report('playing');
  }
}

/** The video and its title show only once the item really plays, so a failed item is never seen. */
function showAndReport(): void {
  // It was still loading when the lockdown started.
  if (held) {
    onPause();

    return;
  }

  visible.value = true;
  report('playing');
}

/** A load that is still on its way finds out it is too late. */
function stopClip(): void {
  clipLoadCount += 1;
  clipController?.stop();
}

function clearItem(): void {
  visible.value = false;
  youTubePendingId = '';
  youTubePlayer?.stopVideo();
  stopClip();
  title.value = '';
}

function finish(next: 'ended' | 'error'): void {
  report(next);
  clearItem();
}

/** Adds a player script to the page and gives what the script put there. */
function addScript(url: string, onLoad: () => void, onError: (reason: Error) => void): void {
  const script = document.createElement('script');

  script.src = url;
  script.onload = onLoad;
  script.onerror = () => onError(new Error(`${url} did not load`));
  document.head.append(script);
}

/** A failed load is forgotten, so the next video tries again. */
function loadYouTubeApi(): Promise<YouTubeApi> {
  youTubeApi ??= new Promise<YouTubeApi>((resolve, reject) => {
    function useApi(): void {
      if (page.YT) {
        resolve(page.YT);
      }
    }

    if (page.YT) {
      useApi();

      return;
    }

    page.onYouTubeIframeAPIReady = useApi;

    addScript(YOUTUBE_SCRIPT_URL, () => {}, (reason) => {
      youTubeApi = undefined;
      reject(reason);
    });
  });

  return youTubeApi;
}

/** Browsers start a video muted. OBS allows sound, so this turns it on. */
function makeAudible(player: YouTubePlayer): void {
  player.setVolume(volume);
  player.unMute();
}

function onYouTubeState({ data, target }: YouTubeEvent): void {
  const next = YOUTUBE_STATES[data];

  if (next === 'playing') {
    makeAudible(target);
    showAndReport();
  } else if (next === 'ended') {
    finish('ended');
  } else if (next) {
    report(next);
  }
}

function startYouTubePlayer(api: YouTubeApi, element: HTMLElement, videoId: string): YouTubePlayer {
  return new api.Player(element, {
    width: '100%',
    height: '100%',
    videoId,
    playerVars: {
      autoplay: 1,
      controls: 0,
      rel: 0,
    },
    events: {
      onReady: ({ target }) => {
        youTubePlayer = target;
        youTubeStarting = false;
        makeAudible(target);

        if (youTubePendingId && youTubePendingId !== videoId) {
          target.loadVideoById(youTubePendingId);
        }
      },
      onStateChange: onYouTubeState,
      onError: () => finish('error'),
    },
  });
}

/** The player takes commands only after onReady, so a video that comes before that waits in youTubePendingId. */
async function playYouTube(videoId: string): Promise<void> {
  youTubePendingId = videoId;

  if (youTubePlayer) {
    youTubePlayer.loadVideoById(videoId);

    return;
  }

  if (youTubeStarting) return;

  youTubeStarting = true;

  try {
    const api = await loadYouTubeApi();

    if (youTubePendingId && youTubeMount.value) {
      startYouTubePlayer(api, youTubeMount.value, youTubePendingId);
    } else {
      youTubeStarting = false;
    }
  } catch (error) {
    console.error('[media_share]', error);
    youTubeStarting = false;
    report('error');
  }
}

/** A clip that reaches its end pauses first. That pause is the end, not a pause. */
function isAtEnd(): boolean {
  const length = knownDuration();

  return length > 0 && positionSeconds() >= length - 0.25;
}

function onClipPause(): void {
  if (!isAtEnd()) {
    report('paused');
  }
}

async function ensureClipController(): Promise<NnzClipController> {
  const { createClipController } = await NomNomz.loadClipPlayer();

  clipController ??= createClipController(CLIP_CONTAINER_ID, {
    onPlaying: showAndReport,
    onPause: onClipPause,
    onEnded: () => finish('ended'),
    onError: () => finish('error'),
  });

  return clipController;
}

async function playClip(slug: string): Promise<void> {
  clipLoadCount += 1;

  const loadNumber = clipLoadCount;

  try {
    const controller = await ensureClipController();

    if (loadNumber !== clipLoadCount) return;

    await controller.play({
      slug,
      id: `${requestId ?? slug}:${loadNumber}`,
      title: title.value,
      volume,
    });
  } catch (error) {
    console.error('[media_share]', error);

    if (loadNumber === clipLoadCount) {
      finish('error');
    }
  }
}

/** Keeps the last level when the command has none. */
function setVolume(level: number | null | undefined): void {
  if (typeof level !== 'number') return;

  const whole = Math.round(level);

  volume = Math.min(100, Math.max(0, whole));
}

function onLoad(command: Command): void {
  held = false;
  requestId = command.requestId || null;
  sourceType.value = command.sourceType || '';
  title.value = command.title || '';
  durationSeconds = Number(command.durationSeconds) || 0;
  setVolume(command.volume);

  if (!command.mediaRef) {
    report('error');

    return;
  }

  visible.value = false;

  if (sourceType.value === 'youtube') {
    stopClip();
    playYouTube(command.mediaRef);
  } else if (isClip()) {
    youTubePlayer?.stopVideo();
    playClip(command.mediaRef);
  } else {
    report('error');
  }
}

/** A lockdown started: the item leaves the screen and waits, paused, for the play command after it. */
function onRetract(data: NnzWidgetEventMap['retract']): void {
  if (data?.reason !== 'lockdown') return;

  held = true;
  visible.value = false;
  onPause();
}

function onPlay(): void {
  held = false;
  youTubePlayer?.playVideo();
  quiet(activeClipPlayer()?.play());
}

function onPause(): void {
  youTubePlayer?.pauseVideo();
  quiet(activeClipPlayer()?.pause());
}

function onSeek({ positionSeconds: seconds }: Command): void {
  if (typeof seconds !== 'number') return;

  youTubePlayer?.seekTo(seconds, true);
  quiet(activeClipPlayer()?.time(seconds));
}

function onVolume(command: Command): void {
  if (typeof command.volume !== 'number') return;

  setVolume(command.volume);
  youTubePlayer?.setVolume(volume);
  quiet(activeClipPlayer()?.volume(volume));
}

const COMMANDS: Readonly<Record<string, ((command: Command) => void) | undefined>> = {
  load: onLoad,
  play: onPlay,
  pause: onPause,
  seek: onSeek,
  volume: onVolume,
  stop: () => finish('ended'),
};

function onCommand(command: Command): void {
  COMMANDS[command.command]?.(command);
}

// A new margin or scale changes the room, but not the size of anything the observer watches.
watch(() => ({ ...settings }), fitSoon);

onMounted(() => {
  if (card.value?.parentElement) {
    fitObserver?.observe(card.value.parentElement);
    fitObserver?.observe(card.value);
  }

  fitSoon();
  NomNomz.on('media_share_command', onCommand);
  NomNomz.on('retract', onRetract);
  reportTimer = window.setInterval(reportWhilePlaying, REPORT_INTERVAL_MS);
});

onUnmounted(() => {
  window.clearInterval(reportTimer);
  fitObserver?.disconnect();
  NomNomz.off('media_share_command', onCommand);
  NomNomz.off('retract', onRetract);
});
</script>

<template>
  <div
    ref="card"
    class="nnz-widget nnz-card nnz-placed nnz-mediashare"
    :class="{ 'is-hidden': !visible }"
    :data-anchor="settings.anchor"
    :style="{ width: cardWidth }"
  >
    <div ref="frame" class="frame">
      <div v-show="sourceType === 'twitch_clip'" id="nnz-clip-player" class="player" />
      <div v-show="sourceType === 'youtube'" ref="youTubeMount" class="player" />
    </div>
    <div v-if="settings.showTitle && title" class="nnz-row title">
      <span class="nnz-grow">{{ title }}</span>
    </div>
  </div>
</template>

<style scoped>
/* The most room the card has at its place. Registered as lengths, so fitCard reads them in pixels. */
@property --room-width {
  syntax: '<length>';
  inherits: false;
  initial-value: 0px;
}
@property --room-height {
  syntax: '<length>';
  inherits: false;
  initial-value: 0px;
}
/* Starts at the full browser source width less the edge offset; fitCard then narrows it so the 16:9 video
   and the card's padding, border and title fit the height too. */
.nnz-mediashare {
  /* In the middle of a side, two different margins move the card, and that shift is taken off. */
  --room-width: calc(100vw - max(var(--nnz-ml) - var(--nnz-mr), var(--nnz-mr) - var(--nnz-ml)));
  --room-height: calc(100vh - max(var(--nnz-mt) - var(--nnz-mb), var(--nnz-mb) - var(--nnz-mt)));
  width: calc(100vw - var(--nnz-inset-left) - var(--nnz-inset-right));
  display: flex;
  flex-direction: column;
  gap: 0.725rem;
}
/* Against an edge, the card keeps its distance on both sides. */
.nnz-mediashare[data-anchor$='left'],
.nnz-mediashare[data-anchor$='right'] {
  --room-width: calc(100vw - var(--nnz-inset-left) - var(--nnz-inset-right));
}
.nnz-mediashare[data-anchor^='top'],
.nnz-mediashare[data-anchor^='bottom'] {
  --room-height: calc(100vh - var(--nnz-inset-top) - var(--nnz-inset-bottom));
}
/* Hidden, not display:none, so a YouTube iframe still loads and plays while the frame is not shown. */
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
.title {
  flex: none;
}
</style>
