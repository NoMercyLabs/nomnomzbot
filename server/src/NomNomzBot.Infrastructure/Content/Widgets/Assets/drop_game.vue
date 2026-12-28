<!--
  Drop game
  Every viewer who types !drop falls from the sky and tries to land on the target.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .sway and change 1s to 0.2s. Now they wobble!
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import type { ComponentPublicInstance } from 'vue';
import { computed, onMounted, onUnmounted, reactive, ref, useTemplateRef, watch } from 'vue';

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
  gameType: field.select('parachute', {
    seedlingdrop: 'Coding Garden',
    parachute: 'PixelPlush',
  }, {
    label: 'Game type',
    help: 'Coding Garden drops seeds that grow into seedlings. PixelPlush drops parachutes. A change during a round applies after that round, and each type keeps its own settings.',
    section: 'Content',
  }),
  hideAfterMs: field.number(12000, {
    label: 'Hide after (ms)',
    section: 'Behavior',
    min: 0,
    step: 100,
  }),
  soundVolume: field.number(100, {
    label: 'Sound volume (%)',
    help: 'How loud the sounds of the theme pack play. 0 is silent. The master volume and the mute of the channel also apply.',
    section: 'Behavior',
    min: 0,
    max: 100,
    step: 5,
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
  seedlingdrop_pack_id: field.select('seedlingdrop', {
    parachute: 'Parachute',
    seedlingdrop: 'Coding Garden',
  }, {
    label: 'Coding Garden theme',
    help: 'The art of the Coding Garden game: what falls, where it lands and what grows there.',
    section: 'Appearance',
    showWhen: { gameType: 'seedlingdrop' },
  }),
  pack_id: field.select('parachute', {
    parachute: 'Parachute',
    seedlingdrop: 'Coding Garden',
  }, {
    label: 'Theme pack',
    help: 'The art of the game: what falls, where it lands and what grows there.',
    section: 'Appearance',
    showWhen: { gameType: 'parachute' },
  }),
});

type GameType = typeof settings.gameType;
type Size = NnzDropPackSize;
type Styles = Record<string, string>;
type Outcome = 'hit' | 'land' | 'miss';

type GameFrame =
  | NnzWidgetEventMap['game.lobby'] |
  NnzWidgetEventMap['game.running'] |
  NnzWidgetEventMap['game.resolved'];

interface Flight {
  id: number;
  frame: NnzGameDropFrame;
  score: number;
  down: boolean;
  /** True when the viewer's own picture did not load, so the pack's picture is drawn. */
  imageFailed: boolean;
}

const DEFAULT_HIDE_AFTER_MS = 12_000;
const DEFAULT_TARGET = 50;
const DEFAULT_RADIUS = 10;
const FLIGHT_MS = 5000;
const GROW_MS = 900;
const SWAY_ROUND_MS = 2000;
const NAME_HEIGHT = 40;
const SMALLEST_NAME = 24;
const EFFECT_LAYER = 9;
const GAME_EVENTS = ['game.lobby', 'game.running', 'game.resolved'] as const;

const visible = ref(false);
const target = ref(DEFAULT_TARGET);
const radius = ref(DEFAULT_RADIUS);
const flights = ref<Flight[]>([]);
/** The type of the round on screen. A changed setting waits for the next round. */
const roundType = ref<GameType>('parachute');
const pack = ref<NnzDropPackManifest>();
const packUrl = ref('');
/** The text of each drawing by its link. It goes into the page, so its colors follow the theme. */
const drawings: Styles = reactive({});
const scale = ref(1);
const root = useTemplateRef('root');
const started = new Set<number>();
/** The master volume of the channel, 0 while muted. The bot sends it only when it is below 100. */
let channelVolume = 100;
let roundOpen = false;
let wantedPack = '';
let pendingPack: NnzDropPack | undefined;
let nextId = 0;
let hideTimer: number | undefined;
let observer: ResizeObserver | undefined;

const stage = computed<Size>(() => pack.value?.stage ?? { w: 1920, h: 1080 });
const slots = computed(() => pack.value?.slots);
/** A name with an outline has an edge in the background color. Any other name is a filled pill. */
const outlined = computed(() => pack.value?.labels?.tag === 'outline');

/** Where a drop stands: the top of the ground. */
const groundY = computed(() => {
  const ground = slots.value?.target;

  return ground
    ? stage.value.h - ground.size.h + ground.hitbox.y
    : stage.value.h;
});

/** How far the carrier sticks out above the payload. */
const carrierLift = computed(() => {
  const carrierHeight = slots.value?.carrier?.size.h ?? 0;

  return Math.max(0, carrierHeight - (slots.value?.payload.tuck ?? 0));
});

/** 0, 50 or 100 percent: the point of the play field that stays on the same point of the browser source. */
function shareOf(near: boolean, far: boolean): number {
  if (near)
    return 0;

  return far
    ? 100
    : 50;
}

const stageStyle = computed(() => {
  const { anchor } = settings;
  const across = shareOf(anchor.endsWith('left'), anchor.endsWith('right'));
  const down = shareOf(anchor.startsWith('top'), anchor.startsWith('bottom'));

  return {
    ...sizeStyle(stage.value),
    left: `${across}%`,
    top: `${down}%`,
    transformOrigin: `${across}% ${down}%`,
    transform: `translate(-${across}%, -${down}%) scale(${scale.value})`,
  };
});

const bandStyle = computed(() => {
  const ground = slots.value?.target;

  if (!ground)
    return {};

  const box = boxStyle({ w: stage.value.w, h: ground.size.h }, ground.z);

  if (!ground.src)
    return box;

  return {
    ...box,
    backgroundImage: `url("${linkOf(ground.src, packUrl.value)}")`,
    backgroundSize: `${ground.size.w}px ${ground.size.h}px`,
    backgroundRepeat: ground.repeat === 'x'
      ? 'repeat-x'
      : 'no-repeat',
  };
});

/** The marker is as wide as the zone that scores, and its middle sits on the ground. */
const marker = computed(() => {
  const ground = slots.value?.target;

  if (!ground?.marker)
    return undefined;

  const { size, src } = ground.marker;
  const zone = (radius.value * 2 * stage.value.w) / 100;
  const width = (zone * size.w) / ground.hitbox.w;
  const height = (width * size.h) / size.w;

  return {
    art: drawing(src),
    style: {
      ...boxStyle({ w: width, h: height }, (ground.z ?? 1) + 1),
      left: `${stageX(target.value) - width / 2}px`,
      top: `${groundY.value - height / 2}px`,
    },
  };
});

const labelStyle = computed(() => {
  const { text, background } = pack.value?.labels?.colors ?? {};
  const style: Styles = {};

  if (text?.startsWith('--nnz-')) {
    style.color = `var(${text})`;
  }

  if (background?.startsWith('--nnz-')) {
    style[outlined.value
      ? '--drop-edge'
      : 'background'] = `var(${background})`;
  }

  return style;
});

/** The box of a drop is its payload. The carrier hangs above it, and its lines reach down over it. */
const dropStyle = computed(() => {
  const payload = slots.value?.payload;

  return payload && {
    ...boxStyle(payload.size, payload.z ?? 3),
    '--drop-tuck': `${payload.tuck ?? 0}px`,
    '--drop-lift': `${carrierLift.value}px`,
  };
});

function sized(url: string, width: number): string {
  return NomNomz.image(url, width);
}

function sizeStyle(size: Size): Styles {
  return { width: `${size.w}px`, height: `${size.h}px` };
}

function boxStyle(size: Size, layer = 1): Styles {
  return { ...sizeStyle(size), zIndex: String(layer) };
}

/** The server counts a place from 0 (left) to 100 (right). */
function stageX(place: number): number {
  return (place * stage.value.w) / 100;
}

function linkOf(source: string | null | undefined, base: string): string {
  return source && base
    ? new URL(source, base).href
    : '';
}

function drawing(source: string | null | undefined): string {
  return drawings[linkOf(source, packUrl.value)] ?? '';
}

function sourcesOf({ slots: parts, effects = [] }: NnzDropPackManifest): string[] {
  const pictures = [
    parts.background,
    parts.foreground,
    parts.carrier,
    parts.payload,
    parts.target.marker,
    parts.landed.miss,
    ...parts.landed.stages,
    ...effects,
  ];

  return pictures.flatMap((picture) => picture?.src || []);
}

function removeHandlers(element: Element): void {
  element.getAttributeNames()
    .filter((name) => name.startsWith('on'))
    .forEach((name) => element.removeAttribute(name));
}

/** Makes a drawing fill its box from the bottom. Scripts and event handlers never reach the page. */
function cleanDrawing(text: string): string {
  const parsed = new DOMParser().parseFromString(text, 'image/svg+xml');
  const svg = parsed.documentElement;

  if (svg.localName !== 'svg' || parsed.querySelector('parsererror'))
    return '';

  parsed.querySelectorAll('script, foreignObject').forEach((element) => element.remove());
  parsed.querySelectorAll('*').forEach(removeHandlers);
  svg.setAttribute('preserveAspectRatio', 'xMidYMax meet');
  svg.setAttribute('width', '100%');
  svg.setAttribute('height', '100%');

  return new XMLSerializer().serializeToString(svg);
}

async function loadDrawing(url: string): Promise<void> {
  if (url in drawings) return;

  const text = await NomNomz.data.dropArt(url);

  drawings[url] = cleanDrawing(text);
}

function outcomeOf({ frame, score }: Flight): Outcome {
  if (frame.hit)
    return 'hit';

  return score > 0
    ? 'land'
    : 'miss';
}

function landedDrawing({ score }: Flight): string {
  const landed = slots.value?.landed;

  if (score <= 0)
    return drawing(landed?.miss?.src);

  const reached = landed?.stages.filter(({ minScore }) => score >= minScore);

  return drawing(reached?.at(-1)?.src);
}

/** What landed takes the place of the payload. A miss without a picture leaves the payload standing. */
function isGone(flight: Flight): boolean {
  return flight.down && landedDrawing(flight) !== '';
}

/** A higher score grows a bigger plant. */
function landedSize({ score }: Flight): Size {
  const { size = { w: 0, h: 0 }, growWithScore } = slots.value?.landed ?? {};

  if (!growWithScore || score <= 0)
    return size;

  const { minScale, maxScale } = growWithScore;
  const growth = minScale + (maxScale - minScale) * (Math.min(100, score) / 100);

  return { w: size.w * growth, h: size.h * growth };
}

/** The plant and its name grow together from the ground. */
function plantStyle(flight: Flight): Styles {
  const landed = slots.value?.landed;
  const width = landedSize(flight).w;

  return {
    zIndex: String(landed?.z ?? 2),
    width: `${width}px`,
    left: `${stageX(flight.frame.landingX) - width / 2}px`,
    bottom: `${stage.value.h - groundY.value}px`,
    animationDuration: `${landed?.growMs ?? GROW_MS}ms`,
  };
}

/** A higher score gives a bigger name, and a low score stays readable. */
function plantNameStyle({ score }: Flight): Styles {
  return { ...labelStyle.value, fontSize: `${Math.max(SMALLEST_NAME, score * 0.4)}px` };
}

/** The whole drop swings around its middle. Each drop starts at its own point of the swing. */
function swayStyle({ frame }: Flight): Styles {
  const payloadHeight = slots.value?.payload.size.h ?? 0;
  const middle = (payloadHeight - carrierLift.value - NAME_HEIGHT) / 2;
  const delay = Math.round(seededShare(frame) * SWAY_ROUND_MS);

  return {
    '--drop-sway': `${pack.value?.motion.sway ?? 0}deg`,
    transformOrigin: `50% ${middle}px`,
    animationDelay: `${-delay}ms`,
  };
}

function effectsOf(flight: Flight): { art: string; style: Styles }[] {
  const effect = flight.down && pack.value?.effects?.find(({ on }) => on === outcomeOf(flight));

  if (!effect)
    return [];

  return [{
    art: drawing(effect.src),
    style: {
      ...boxStyle(effect.size, EFFECT_LAYER),
      left: `${stageX(flight.frame.landingX) - effect.size.w / 2}px`,
      top: `${groundY.value - effect.size.h / 2}px`,
    },
  }];
}

function seedOf({ seed, player }: NnzGameDropFrame): number {
  try {
    const whole = BigInt(seed);

    return Number(BigInt.asUintN(32, whole));
  } catch {
    return [...player].reduce((sum, letter) => (sum * 31 + letter.charCodeAt(0)) >>> 0, 0);
  }
}

/** A number from 0 to 1 made from the seed, so every screen draws the same swing. */
function seededShare(frame: NnzGameDropFrame): number {
  const start = (seedOf(frame) + 0x6D2B79F5) >>> 0;
  let mixed = Math.imul(start ^ (start >>> 15), start | 1);

  mixed ^= mixed + Math.imul(mixed ^ (mixed >>> 7), mixed | 61);

  return ((mixed ^ (mixed >>> 14)) >>> 0) / 4294967296;
}

function play(name: 'spawn' | Outcome): void {
  const source = pack.value?.sounds?.[name];

  if (!source) return;

  const volume = (settings.soundVolume / 100) * (channelVolume / 100);

  if (volume <= 0) return;

  const sound = new Audio(linkOf(source, packUrl.value));

  sound.volume = Math.min(1, volume);
  sound.play().catch(() => {});
}

/** The way down at a steady speed. In Coding Garden the server sends each bump, and this follows its path. */
function keyframesOf({ landingX, spawnX, path, flightMs }: NnzGameDropFrame): Keyframe[] {
  const payload = slots.value?.payload.size ?? { w: 0, h: 0 };
  const carrierHeight = slots.value?.carrier?.size.h ?? 0;
  const fromY = -(payload.h + carrierHeight + NAME_HEIGHT);
  const toY = groundY.value - payload.h;

  function frameAt(place: number, share: number): Keyframe {
    const left = stageX(place) - payload.w / 2;
    const top = fromY + (toY - fromY) * share;

    return { transform: `translate(${left}px, ${top}px)`, offset: share };
  }

  if (flightMs && path) {
    const last = path.length - 1;

    return path.map(({ t: time, x: place }, index) => {
      const share = Math.min(time, flightMs) / flightMs;
      const frame = frameAt(place, share);

      if (index === 0)
        return { ...frame, offset: 0 };

      return index === last
        ? { ...frame, offset: 1 }
        : frame;
    });
  }

  // Without a start place the drop still moves sideways, away from the nearest edge.
  const sideStep = landingX > 50
    ? -25
    : 25;

  const startX = Number.isFinite(spawnX)
    ? spawnX
    : landingX + sideStep;

  return [frameAt(startX, 0), frameAt(landingX, 1)];
}

function followsPath({ path, flightMs }: NnzGameDropFrame): boolean {
  return roundType.value === 'seedlingdrop' && (path?.length ?? 0) >= 2 && (flightMs ?? 0) > 0;
}

function land(flight: Flight): void {
  if (!flights.value.includes(flight)) return;

  flight.down = true;
  play(outcomeOf(flight));
  usePendingPack();
}

/** Vue calls this on every draw; a drop starts its flight once. */
function fly(element: ComponentPublicInstance | Element | null, flight: Flight): void {
  if (!(element instanceof HTMLElement) || started.has(flight.id) || !slots.value) return;

  started.add(flight.id);
  play('spawn');

  if (typeof element.animate !== 'function') {
    land(flight);

    return;
  }

  const { frame } = flight;

  const route = followsPath(frame)
    ? frame
    : {
        ...frame,
        path: null,
        flightMs: null,
      };

  const animation = element.animate(keyframesOf(route), {
    duration: route.flightMs ?? FLIGHT_MS,
    easing: 'linear',
    fill: 'forwards',
  });

  animation.onfinish = () => land(flight);
}

function rescale(): void {
  if (!root.value) return;

  const { clientWidth, clientHeight } = root.value;

  scale.value = Math.min(clientWidth / stage.value.w, clientHeight / stage.value.h);
}

/** A new pack waits until no drop is in the air. */
function usePendingPack(): void {
  if (!pendingPack || flights.value.some(({ down }) => !down)) return;

  pack.value = pendingPack.manifest;
  packUrl.value = pendingPack.url;
  pendingPack = undefined;
  rescale();
}

async function loadPack(id: string, wanted: string): Promise<void> {
  try {
    const loaded = await NomNomz.data.dropPack(id);
    const links = sourcesOf(loaded.manifest).map((source) => linkOf(source, loaded.url));

    await Promise.all(links.map(loadDrawing));

    if (wanted !== wantedPack) return;

    pendingPack = loaded;
    usePendingPack();
  } catch {
    NomNomz.reportError(`drop game: the theme pack "${id}" did not load, the current one stays`);
  }
}

/** During a round the type and the pack stay as they are. */
function useType(type: GameType): void {
  if (roundOpen) return;

  const id = type === 'seedlingdrop'
    ? settings.seedlingdrop_pack_id
    : settings.pack_id;

  const wanted = `${type}:${id}`;

  roundType.value = type;

  if (pack.value && wanted === wantedPack) return;

  wantedPack = wanted;
  loadPack(id, wanted);
}

function useSettings(): void {
  useType(settings.gameType);
}

function isGameType(type: string | null | undefined): type is GameType {
  return type === 'seedlingdrop' || type === 'parachute';
}

function hide(): void {
  visible.value = false;
}

/** The round keeps the type it opened with, also when the setting changes. */
function openRound({ gameType, ...round }: NnzGameRoundOpenFrame): void {
  window.clearTimeout(hideTimer);
  flights.value = [];
  started.clear();
  usePendingPack();
  roundOpen = false;

  useType(isGameType(gameType)
    ? gameType
    : settings.gameType);

  roundOpen = true;
  visible.value = true;
  target.value = round.target ?? DEFAULT_TARGET;
  radius.value = round.radius || DEFAULT_RADIUS;
}

function addDrop(frame: NnzGameDropFrame): void {
  const fallbackScore = frame.hit
    ? 50
    : 0;

  visible.value = true;

  flights.value.push({
    id: nextId,
    frame,
    score: frame.score ?? fallbackScore,
    down: false,
    imageFailed: false,
  });

  nextId += 1;
}

function closeRound(): void {
  roundOpen = false;
  useSettings();
  window.clearTimeout(hideTimer);
  hideTimer = window.setTimeout(hide, settings.hideAfterMs || DEFAULT_HIDE_AFTER_MS);
}

function onFrame(frame: GameFrame): void {
  if (frame.kind === 'round_open') {
    openRound(frame);
  } else if (frame.kind === 'drop') {
    addDrop(frame);
  } else if (frame.kind === 'cancelled') {
    closeRound();
  } else if (frame.kind === 'results') {
    target.value = frame.target ?? target.value;
    closeRound();
  }
}

watch(() => [settings.gameType, settings.pack_id, settings.seedlingdrop_pack_id], useSettings);

onMounted(() => {
  if (typeof ResizeObserver === 'function' && root.value) {
    observer = new ResizeObserver(rescale);
    observer.observe(root.value);
  }

  rescale();
  useSettings();

  NomNomz.onSettings(({ channelMasterVolume }) => {
    channelVolume = Number(channelMasterVolume ?? 100);
  });

  GAME_EVENTS.forEach((type) => NomNomz.on(type, onFrame));
});

onUnmounted(() => {
  observer?.disconnect();
  window.clearTimeout(hideTimer);
  GAME_EVENTS.forEach((type) => NomNomz.off(type, onFrame));
});
</script>

<template>
  <div ref="root" class="nnz-widget nnz-drop" :data-game-type="roundType">
    <Transition name="nnz">
      <div v-if="visible && slots" class="scene">
        <div v-if="flights.length" class="stage" :style="stageStyle">
          <span
            v-if="slots.background"
            class="layer art"
            :style="boxStyle(stage, slots.background.z)"
            v-html="drawing(slots.background.src)"
          />
          <div class="band" :style="bandStyle" />
          <span v-if="marker" class="marker art" :style="marker.style" v-html="marker.art" />

          <template v-for="flight in flights" :key="flight.id">
            <div v-if="isGone(flight)" class="plant" :style="plantStyle(flight)">
              <span
                v-if="flight.score > 0"
                class="name nnz-plain"
                :class="outlined ? 'is-outline' : 'nnz-pill'"
                :style="plantNameStyle(flight)"
              >{{ flight.frame.player }}</span>
              <span class="landed art" :style="sizeStyle(landedSize(flight))" v-html="landedDrawing(flight)" />
            </div>
            <span
              v-for="effect in effectsOf(flight)"
              :key="effect.art"
              class="effect art"
              :style="effect.style"
              v-html="effect.art"
            />
          </template>

          <div
            v-for="flight in flights"
            :key="`drop${flight.id}`"
            :ref="(element) => fly(element, flight)"
            class="drop"
            :class="{ 'is-down': flight.down, 'is-gone': isGone(flight) }"
            :style="dropStyle"
          >
            <div class="sway" :style="swayStyle(flight)">
              <span
                v-if="slots.carrier"
                class="carrier art"
                :style="boxStyle(slots.carrier.size, slots.carrier.z)"
                v-html="drawing(slots.carrier.src)"
              />
              <img
                v-if="flight.frame.image && !flight.imageFailed"
                class="frame picture"
                :class="{ 'is-round': flight.frame.image.round }"
                :src="sized(flight.frame.image.src, slots.payload.size.w)"
                alt=""
                @error="flight.imageFailed = true"
              >
              <span v-else class="frame art" v-html="drawing(slots.payload.src)" />
              <span
                class="name nnz-plain flying"
                :class="outlined ? 'is-outline' : 'nnz-pill'"
                :style="labelStyle"
              >{{ flight.frame.player }}</span>
            </div>
            <span v-if="flight.down && flight.score > 0" class="score nnz-chip">{{ flight.score }}</span>
          </div>

          <span
            v-if="slots.foreground"
            class="layer art"
            :style="boxStyle(stage, slots.foreground.z)"
            v-html="drawing(slots.foreground.src)"
          />
        </div>
      </div>
    </Transition>
  </div>
</template>

<style>
/* The play field is fitted to the screen with one scale(), so its rem parts must not also grow with the canvas:
   a rem here is 16 stage pixels times the Size setting, and the fit carries it to the screen once. */
html:has(.nnz-widget.nnz-drop) {
  font-size: calc(16px * var(--nnz-size, 1));
}
</style>

<style scoped>
.nnz-drop {
  position: fixed;
  inset: 0;
  overflow: hidden;
  pointer-events: none;
  /* The pack's green parts take the channel's own color in every theme. */
  --drop-own: var(--nnz-accent);
  --drop-canopy: var(--drop-own);
  --drop-shade: color-mix(in srgb, var(--drop-own) 45%, #121212); /* theme-exempt: the canopy art's own shadow tone */
  --drop-shade-dark: color-mix(in srgb, var(--drop-own) 25%, #121212); /* theme-exempt: the canopy art's own shadow tone */
}
/* Print puts the channel's color on the surface; its accent is the ink. */
[data-nnz-theme='print'] .nnz-drop {
  --drop-own: var(--nnz-surface);
}
/* Classic keeps the pack's own outline and gold; the other themes draw them in their line and accent. */
[data-nnz-theme='sticker'] .nnz-drop,
[data-nnz-theme='ink'] .nnz-drop,
[data-nnz-theme='print'] .nnz-drop {
  --drop-canopy-alt: var(--nnz-line);
  --drop-outline: var(--nnz-line);
  --drop-gold: var(--nnz-accent);
}
.scene {
  position: absolute;
  inset: 0;
}
.stage {
  position: absolute;
}
.stage > * {
  position: absolute;
}
.layer {
  left: 0;
  top: 0;
}
.band {
  left: 0;
  bottom: 0;
}
.art {
  display: block;
}
.art :deep(svg) {
  display: block;
  width: 100%;
  height: 100%;
  overflow: visible;
}
.marker,
.landed {
  filter: drop-shadow(5px 5px 5px rgb(0 0 0 / 0.55)); /* theme-exempt: SeedlingDrop's ground shadow, a shade not a color */
}
/* The plant and the name above it grow from nothing at the ground point, linear like SeedlingDrop. */
.plant {
  display: flex;
  flex-direction: column;
  align-items: center;
  transform-origin: 50% 100%;
  animation: grow 900ms linear both;
}
.effect {
  animation: burst 900ms var(--nnz-ease) both;
}
.drop {
  left: 0;
  top: 0;
  will-change: transform;
}
.sway {
  position: absolute;
  inset: 0;
  animation: sway 1s ease-in-out infinite alternate;
}
.is-down .sway {
  animation: none;
}
.carrier {
  position: absolute;
  left: 50%;
  bottom: calc(100% - var(--drop-tuck, 0px));
  translate: -50% 0;
  transform-origin: 50% 100%;
  transition: scale 1s;
}
.is-down .carrier {
  scale: 0;
}
.frame {
  position: absolute;
  inset: 0;
  width: 100%;
  height: 100%;
  transition: opacity 1s;
}
/* A dropped picture fills the payload box whole; an avatar is cut to a circle. */
.picture {
  object-fit: contain;
}
.picture.is-round {
  object-fit: cover;
  border-radius: 50%;
}
.is-gone .frame,
.is-gone .flying {
  opacity: 0;
}
.name {
  padding: 4px 14px;
  font-size: 22px;
  font-weight: 800;
  line-height: 1.1;
  white-space: nowrap;
  max-width: 320px;
  overflow: hidden;
  text-overflow: ellipsis;
  box-shadow: none;
}
/* In flight the name rides above the canopy; on a miss it drops to just above the payload that stays. */
.flying {
  position: absolute;
  left: 50%;
  bottom: calc(100% + var(--drop-lift, 0px));
  translate: -50% 0;
  transition: translate 1s, opacity 1s;
}
.is-down .flying {
  translate: -50% var(--drop-lift, 0px);
}
.is-outline {
  padding: 0 2px;
  background: none;
  font-size: 32px;
  text-shadow:
    2px 0 0 var(--drop-edge), -2px 0 0 var(--drop-edge), 0 2px 0 var(--drop-edge), 0 -2px 0 var(--drop-edge),
    2px 2px 0 var(--drop-edge), -2px -2px 0 var(--drop-edge), 2px -2px 0 var(--drop-edge), -2px 2px 0 var(--drop-edge);
}
.score {
  position: absolute;
  left: 50%;
  bottom: calc(100% + 12px);
  translate: -50% 0;
  font-size: 26px;
  animation: pop 1800ms var(--nnz-ease) both;
}
@keyframes grow {
  0% { scale: 0; }
  100% { scale: 1; }
}
@keyframes sway {
  0% { rotate: calc(var(--drop-sway, 0deg) * -1); }
  100% { rotate: var(--drop-sway, 0deg); }
}
@keyframes burst {
  0% { opacity: 0; scale: 0.3; }
  30% { opacity: 1; scale: 1.1; }
  100% { opacity: 0; scale: 1.3; }
}
@keyframes pop {
  0% { opacity: 0; scale: 0.6; }
  20% { opacity: 1; scale: 1.15; }
  80% { opacity: 1; scale: 1; }
  100% { opacity: 0; scale: 1; }
}
</style>
