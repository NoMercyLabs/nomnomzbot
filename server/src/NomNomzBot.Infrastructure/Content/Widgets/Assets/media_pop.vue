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
    contain: 'Contain (whole picture, no cropping)',
    cover: 'Cover (fill the box, crop the edges)',
    fill: 'Stretch (fill the box, change the shape)',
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
  fit: string;
  animation: string;
  volume: number;
  leaving: boolean;
  style: Record<string, string>;
}

const LEAVE_MS = 300;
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

/** Pixels of the browser source from its top left corner; with no x or y the pop is centered on that axis. */
function boxOf(event: NnzWidgetEventMap['media_pop_show']): Record<string, string> {
  const width = event.width ?? settings.defaultWidth;
  const height = event.height ?? settings.defaultHeight;
  const left = event.x ?? Math.round((window.innerWidth - width) / 2);
  const top = event.y ?? Math.round((window.innerHeight - height) / 2);

  return {
    left: `${left}px`,
    top: `${top}px`,
    width: `${width}px`,
    height: `${height}px`,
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
    fit: choose(event.fit, FITS, settings.defaultFit),
    animation: choose(event.animation, ANIMATIONS, settings.defaultAnimation),
    volume: event.volume,
    leaving: false,
    style: boxOf(event),
  };

  pops.value.push(pop);
  later(() => leave(pop), event.durationMs);
}

onMounted(() => {
  NomNomz.on('media_pop_show', onShow);
});

onUnmounted(() => {
  timers.forEach((timer) => window.clearTimeout(timer));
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
        :style="{ objectFit: pop.fit }"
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
        :style="{ objectFit: pop.fit }"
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
