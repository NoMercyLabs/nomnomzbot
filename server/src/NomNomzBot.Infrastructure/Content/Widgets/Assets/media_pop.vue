<!--
  Media pop
  Shows one picture, GIF or clip each time a reward or command runs the Show media step. Empty until one plays.

  Have fun making changes to this file and make it your own!

  Try this first: find LEAVE_MS near the top and make the exit slower.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { onMounted, onUnmounted, ref } from 'vue';

const settings = NomNomz.defineSettings({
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
  defaultWidth: field.number(480, {
    label: 'Width (px)',
    help: 'How wide a pop is when the step does not set a width. Counted in pixels of the browser source.',
    section: 'Layout',
    min: 16,
    max: 7680,
    step: 1,
  }),
  defaultHeight: field.number(270, {
    label: 'Height (px)',
    help: 'How tall a pop is when the step does not set a height.',
    section: 'Layout',
    min: 16,
    max: 7680,
    step: 1,
  }),
  defaultFit: field.select('contain', {
    contain: 'Whole picture',
    cover: 'Fill and crop',
    fill: 'Stretch',
  }, {
    label: 'Fit',
    help: 'How the picture fills its box when the step does not choose.',
    section: 'Layout',
  }),
  defaultAnimation: field.select('pop', {
    pop: 'Pop (grows in)',
    fade: 'Fade',
    slide_up: 'Slide up',
    none: 'None',
  }, {
    label: 'Animation',
    help: 'How a pop enters and leaves when the step does not choose.',
    section: 'Behavior',
  }),
});

interface Pop {
  id: number;
  url: string;
  kind: string;
  animation: string;
  volume: number;
  leaving: boolean;
  style: Record<string, string>;
}

const LEAVE_MS = 300;
/** The room between a pop and the edge it sticks to, in pixels. */
const EDGE_GAP = 32;
const FITS = ['contain', 'cover', 'fill'];
const ANIMATIONS = ['pop', 'fade', 'slide_up', 'none'];

const pops = ref<Pop[]>([]);
const timers = new Set<number>();
let lastId = 0;

function later(run: () => void, ms: number): void {
  const timer = window.setTimeout(() => {
    timers.delete(timer);
    run();
  }, ms);

  timers.add(timer);
}

/** The step's choice when it is a known one, else the widget's own setting. */
function choose(asked: string | null | undefined, allowed: string[], fallback: string): string {
  return asked && allowed.includes(asked)
    ? asked
    : fallback;
}

/** Where a pop starts on one axis: at the step's own pixel, else at the edge or in the middle, also after a resize. */
function startOf(
  asked: number | null | undefined,
  size: number,
  near: boolean,
  far: boolean,
): string {
  if (typeof asked === 'number')
    return `${asked}px`;

  if (near)
    return `${EDGE_GAP}px`;

  return far
    ? `calc(100% - ${size + EDGE_GAP}px)`
    : `calc(50% - ${Math.round(size / 2)}px)`;
}

/** The step's x and y count from the top left corner of the browser source. */
function boxOf(event: NnzWidgetEventMap['media_pop_show'], fit: string): Record<string, string> {
  const { anchor } = settings;
  const width = event.width ?? settings.defaultWidth;
  const height = event.height ?? settings.defaultHeight;

  return {
    left: startOf(event.x, width, anchor.endsWith('left'), anchor.endsWith('right')),
    top: startOf(event.y, height, anchor.startsWith('top'), anchor.startsWith('bottom')),
    width: `${width}px`,
    height: `${height}px`,
    '--pop-fit': fit,
  };
}

function remove(id: number): void {
  pops.value = pops.value.filter((pop) => pop.id !== id);
}

/** A pop that cannot load leaves at once instead of showing a broken picture. */
function fail(id: number): void {
  remove(id);
}

function leave(pop: Pop): void {
  if (pop.animation === 'none') {
    remove(pop.id);

    return;
  }

  pop.leaving = true;
  later(() => remove(pop.id), LEAVE_MS);
}

function onShow(event: NnzWidgetEventMap['media_pop_show']): void {
  if (!event.url) return;

  const pop: Pop = {
    id: ++lastId,
    url: event.url,
    kind: event.kind,
    animation: choose(event.animation, ANIMATIONS, settings.defaultAnimation),
    volume: event.volume,
    leaving: false,
    style: boxOf(event, choose(event.fit, FITS, settings.defaultFit)),
  };

  pops.value.push(pop);
  later(() => leave(pop), event.durationMs);
}

function stopTimers(): void {
  timers.forEach((timer) => window.clearTimeout(timer));
  timers.clear();
}

/** A lockdown started: every pop leaves at once. */
function onRetract(data: NnzWidgetEventMap['retract']): void {
  if (data?.reason !== 'lockdown') return;

  stopTimers();
  pops.value = [];
}

onMounted(() => {
  NomNomz.on('media_pop_show', onShow);
  NomNomz.on('retract', onRetract);
});

onUnmounted(() => {
  stopTimers();
  NomNomz.off('retract', onRetract);
  NomNomz.off('media_pop_show', onShow);
});
</script>

<template>
  <div v-if="pops.length > 0" class="nnz-widget nnz-media-pop">
    <div
      v-for="pop in pops"
      :key="pop.id"
      class="pop"
      :class="[`in-${pop.animation}`, { leaving: pop.leaving }]"
      :style="pop.style"
    >
      <video
        v-if="pop.kind === 'video'"
        :src="pop.url"
        :volume.prop="pop.volume / 100"
        :muted="pop.volume === 0"
        autoplay
        loop
        playsinline
        @error="fail(pop.id)"
      ></video>
      <img
        v-else
        :src="pop.url"
        alt=""
        @error="fail(pop.id)"
      />
    </div>
  </div>
</template>

<style scoped>
.nnz-media-pop {
  position: fixed;
  inset: 0;
  overflow: hidden;
  pointer-events: none;
}
.pop {
  position: absolute;
}
.pop video,
.pop img {
  width: 100%;
  height: 100%;
  display: block;
  object-fit: var(--pop-fit);
}

/* Enter: each animation plays once, then the pop holds still. Leave: the same motion backwards, as a fade. */
.in-pop { animation: nnz-media-pop-in 0.35s cubic-bezier(0.34, 1.56, 0.64, 1) both; }
.in-fade { animation: nnz-media-fade-in 0.3s ease-out both; }
.in-slide_up { animation: nnz-media-slide-in 0.4s ease-out both; }
.leaving { animation: nnz-media-out 0.3s ease-in forwards; }

@keyframes nnz-media-pop-in {
  from { opacity: 0; transform: scale(0.5); }
  to { opacity: 1; transform: scale(1); }
}
@keyframes nnz-media-fade-in {
  from { opacity: 0; }
  to { opacity: 1; }
}
@keyframes nnz-media-slide-in {
  from { opacity: 0; transform: translateY(4rem); }
  to { opacity: 1; transform: translateY(0); }
}
@keyframes nnz-media-out {
  from { opacity: 1; }
  to { opacity: 0; }
}
</style>
