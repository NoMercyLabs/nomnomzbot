<!--
  Stage
  One-off effects over the whole screen: a runner, confetti, a shake or a flash. Empty until one plays.

  Have fun making changes to this file and make it your own!

  Try this first: find CONFETTI_COLORS near the top and put your own colors in the list.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue';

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
    top: 'Top',
    center: 'Center',
    bottom: 'Bottom',
  }, {
    label: 'Position on screen',
    help: 'Which edge or corner of the browser source this overlay sticks to.',
    section: 'Layout',
  }),
  intensity: field.number(5, {
    label: 'Default intensity',
    section: 'Behavior',
    min: 1,
    max: 10,
    step: 1,
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

interface Effect {
  id: number;
  preset: string;
  text: string;
  color: string;
  intensity: number;
  durationMs: number;
  /** The style of each piece of confetti. */
  pieces: Record<string, string>[];
}

const HEX_COLOR = /^#[0-9a-f]{3,8}$/i;
const CONFETTI_COLORS = ['#ffffff', '#ffd23f', '#3bceac', '#ee4266'] as const;
const DEFAULT_COLOR = '#9146ff';
const SOFT_RED = '#e57373';
const DEFAULT_DURATION_MS = 3000;
const RUNNER_EMOJI = '\u{1F3C3}';

const effects = ref<Effect[]>([]);
const timers = new Set<number>();
let lastId = 0;
/** Flashes closer together than this can harm a viewer, so the widget drops them whatever sent them. */
const MIN_FLASH_GAP_MS = 1000;
/** A flash never gets brighter than this, so it stays soft. */
const MAX_FLASH_PEAK = 0.6;
let lastFlashAt = 0;

/** A shake moves the whole layer with every effect on it, never the stream under it. */
const shake = computed(() => effects.value.find((effect) => effect.preset === 'shake'));

function between(lowest: number, highest: number): number {
  return lowest + Math.random() * (highest - lowest);
}

function intensityOf(asked: number): number {
  return asked >= 1
    ? Math.min(10, Math.round(asked))
    : Math.max(1, settings.intensity);
}

/** The color of the effect, else the theme's main color, else the streamer's own, else the preset's last resort. */
function colorOf(asked: string, preset: string): string {
  const theme = getComputedStyle(document.documentElement).getPropertyValue('--nnz-accent');
  const colors = [asked, theme.trim(), settings.accentColor];
  const lastResort = preset === 'flash'
    ? SOFT_RED
    : DEFAULT_COLOR;

  return colors.find((color) => HEX_COLOR.test(color)) ?? lastResort;
}

/** A piece waits up to 40% of the time and falls for at most 60%, so it is gone at the end. */
function pieceStyle(color: string, durationMs: number): Record<string, string> {
  const size = between(6, 13);

  return {
    left: `${between(0, 100)}%`,
    width: `${size / 16}rem`,
    height: `${(size * 1.6) / 16}rem`,
    background: color,
    animationDelay: `${between(0, 0.4) * durationMs}ms`,
    animationDuration: `${between(0.4, 0.6) * durationMs}ms`,
    '--drift': `${between(-12, 12)}vw`,
    '--spin': `${between(180, 720)}deg`,
  };
}

function confetti(color: string, intensity: number, durationMs: number): Effect['pieces'] {
  const colors = [color, ...CONFETTI_COLORS];

  return Array.from({ length: 20 + intensity * 10 }, (_piece, i) =>
    pieceStyle(colors[i % colors.length] ?? color, durationMs));
}

function remove(id: number): void {
  effects.value = effects.value.filter((effect) => effect.id !== id);
}

function play(effect: Effect): void {
  effects.value.push(effect);

  const timer = window.setTimeout(() => {
    timers.delete(timer);
    remove(effect.id);
  }, effect.durationMs);

  timers.add(timer);
}

function onEffect(event: NnzWidgetEventMap['stage_effect']): void {
  if (!event.preset) return;

  if (event.preset === 'flash') {
    const now = Date.now();

    if (now - lastFlashAt < MIN_FLASH_GAP_MS) return;

    lastFlashAt = now;
  }

  const color = colorOf(event.color ?? '', event.preset);
  const intensity = intensityOf(event.intensity ?? 0);

  const durationMs = event.durationMs > 0
    ? event.durationMs
    : DEFAULT_DURATION_MS;

  play({
    id: ++lastId,
    preset: event.preset,
    text: event.text || RUNNER_EMOJI,
    color,
    intensity,
    durationMs,
    pieces: event.preset === 'confetti'
      ? confetti(color, intensity, durationMs)
      : [],
  });
}

function stopTimers(): void {
  timers.forEach((timer) => window.clearTimeout(timer));
  timers.clear();
}

/** A lockdown started: every effect stops at once. */
function onRetract(data: NnzWidgetEventMap['retract']): void {
  if (data?.reason !== 'lockdown') return;

  stopTimers();
  effects.value = [];
}

onMounted(() => {
  NomNomz.on('stage_effect', onEffect);
  NomNomz.on('retract', onRetract);
});

onUnmounted(() => {
  stopTimers();
  NomNomz.off('retract', onRetract);
  NomNomz.off('stage_effect', onEffect);
});
</script>

<template>
  <div
    v-if="effects.length > 0"
    class="nnz-widget nnz-stage"
    :class="{ shaking: shake }"
    :data-anchor="settings.anchor"
    :style="{ '--amp': (shake?.intensity ?? 0) * 2 }"
  >
    <template v-for="fx in effects" :key="fx.id">
      <div
        v-if="fx.preset === 'run_across'"
        class="runner"
        :style="{
          color: fx.color,
          fontSize: 3 + fx.intensity * 0.6 + 'rem',
          animationDuration: fx.durationMs + 'ms',
        }"
      >
        <span>{{ fx.text }}</span>
      </div>

      <div v-else-if="fx.preset === 'confetti'" class="confetti">
        <span v-for="(piece, i) in fx.pieces" :key="i" class="piece" :style="piece" />
      </div>

      <div
        v-else-if="fx.preset === 'shake'"
        class="rumble"
        :style="{ '--amp': fx.intensity * 2, '--tint': fx.color, animationDuration: fx.durationMs + 'ms' }"
      ></div>

      <div
        v-else-if="fx.preset === 'flash'"
        class="flash"
        :style="{
          background: fx.color,
          '--peak': Math.min(MAX_FLASH_PEAK, 0.15 + fx.intensity * 0.08),
          animationDuration: fx.durationMs + 'ms',
        }"
      ></div>
    </template>
  </div>
</template>

<style scoped>
.nnz-stage {
  position: fixed;
  inset: 0;
  overflow: hidden;
  pointer-events: none;
}
.nnz-stage.shaking {
  animation: nnz-stage-shake 0.1s linear infinite;
}
@keyframes nnz-stage-shake {
  0% { transform: translate(calc(var(--amp) * 0.0625rem), calc(var(--amp) * -0.03125rem)); }
  25% { transform: translate(calc(var(--amp) * -0.0625rem), calc(var(--amp) * 0.03125rem)); }
  50% { transform: translate(calc(var(--amp) * 0.03125rem), calc(var(--amp) * 0.0625rem)); }
  75% { transform: translate(calc(var(--amp) * -0.03125rem), calc(var(--amp) * -0.0625rem)); }
  100% { transform: translate(calc(var(--amp) * 0.0625rem), calc(var(--amp) * -0.03125rem)); }
}

/* run_across: from the left edge to the right edge once. */
.runner {
  position: absolute;
  left: 0;
  top: 55%;
  white-space: nowrap;
  font-weight: 800;
  line-height: 1;
  text-shadow: 0 0.25rem 1rem rgba(0, 0, 0, 0.55); /* theme-exempt: the runner is free art on the stream; this shadow keeps a data-colored glyph readable */
  transform: translateX(-100%);
  animation-name: nnz-run-across;
  animation-timing-function: linear;
  animation-fill-mode: forwards;
}
/* Only the runner has a place of its own; the other effects fill the screen. */
.nnz-stage[data-anchor='top'] .runner {
  top: 4rem;
}
.nnz-stage[data-anchor='bottom'] .runner {
  top: auto;
  bottom: 4rem;
}
/* Each theme draws the runner the way it draws its panels: sticker and print get a hard outline with an offset
   shadow (print's in its lime surface); ink and classic get an outline in their dark surface, ink with its white
   ring around it and classic with the soft shadow above. */
.runner {
  --edge: var(--nnz-line);
  -webkit-text-stroke: 0.5rem var(--edge);
  paint-order: stroke fill;
}
[data-nnz-theme='ink'] .runner,
[data-nnz-theme='classic'] .runner {
  --edge: var(--nnz-surface);
}
/* A drop-shadow filter shadows the outlined glyph as one shape; a text-shadow skips the outline and looks smeared. */
[data-nnz-theme='sticker'] .runner {
  text-shadow: none;
  filter: drop-shadow(0.375rem 0.375rem 0 var(--nnz-line));
}
/* The shadow without an offset fills the middle of a thick letter, which the outline does not reach. */
[data-nnz-theme='print'] .runner {
  text-shadow: 0 0 0 var(--edge);
  filter: drop-shadow(0.5rem 0.5rem 0 var(--nnz-surface));
}
[data-nnz-theme='classic'] .runner {
  text-shadow: 0 0 0 var(--edge), 0 0.25rem 1rem rgba(0, 0, 0, 0.55); /* theme-exempt: the soft shadow of the runner above */
}
/* Four hard shadows, one to each side, draw the ring. */
[data-nnz-theme='ink'] .runner {
  --ring: 0.1875rem;
  text-shadow: 0 0 0 var(--edge);
  filter:
    drop-shadow(var(--ring) 0 0 var(--nnz-line)) drop-shadow(calc(-1 * var(--ring)) 0 0 var(--nnz-line))
    drop-shadow(0 var(--ring) 0 var(--nnz-line)) drop-shadow(0 calc(-1 * var(--ring)) 0 var(--nnz-line));
}
@keyframes nnz-run-across {
  from { transform: translateX(-100%); }
  to { transform: translateX(100vw); }
}

/* confetti: pieces fall from above the top edge to below the bottom edge. */
.confetti {
  position: absolute;
  inset: 0;
}
.piece {
  position: absolute;
  top: -5vh;
  border-radius: 0.125rem;
  opacity: 0;
  animation-name: nnz-fall;
  animation-timing-function: ease-in;
  animation-fill-mode: both;
}
@keyframes nnz-fall {
  0% { opacity: 1; transform: translate(0, 0) rotate(0deg); }
  100% { opacity: 1; transform: translate(var(--drift), 110vh) rotate(var(--spin)); }
}

/* shake: a tinted frame at the screen edge that shakes with the stage layer and fades out. */
.rumble {
  position: absolute;
  inset: 0;
  box-shadow: inset 0 0 calc(var(--amp) * 0.375rem) calc(var(--amp) * 0.0625rem) var(--tint); /* theme-exempt: the edge glow is the shake effect itself, tinted from the effect data */
  animation-name: nnz-fade-out;
  animation-timing-function: ease-out;
  animation-fill-mode: forwards;
}
@keyframes nnz-fade-out {
  from { opacity: 1; }
  to { opacity: 0; }
}

/* flash: the whole screen lights up fast and fades. */
.flash {
  position: absolute;
  inset: 0;
  opacity: 0;
  animation-name: nnz-flash;
  animation-timing-function: ease-out;
  animation-fill-mode: forwards;
}
@keyframes nnz-flash {
  0% { opacity: 0; }
  12% { opacity: var(--peak); }
  100% { opacity: 0; }
}
</style>
