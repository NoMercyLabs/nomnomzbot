<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The real dashboard page of one area, as the bot shows it (Stoney, 2026-12-09: "the actual dashboards features
// showcased as they are in the actual bot"). The picture is the page part alone, at its own shape, taken by
// scripts/capture-showcase.mjs (<area>-page.webp); no staged backdrop, no frame.
// Around it float the widgets that page drives, each a picture of the real widget in one of its looks
// (scripts/capture-widgets.mjs, public/brand/widgets/<name>.webp): "showcase the music related widgets in their
// different styles" (Stoney, 2026-12-09).
import { useIntervalFn } from '@vueuse/core';
import { computed, ref, useTemplateRef } from 'vue';
import { useI18n } from 'vue-i18n';

import { useWheelSideways } from '@/composables/useWheelSideways';

import LiveWidget from '../../components/LiveWidget.vue';
import { widgetWidth } from '../../components/widgetArea';
import type { PreviewArea } from '../preview/previewAreas';
import { driftOf } from './drift';
import type { PlacedWidget } from './placedWidget';

// Every widget around a page shares one size: 1.3 times its true size, if the page were a 1920 wide stream.
const ZOOM = 1.3;
// The pictures' version: raise it with every capture-showcase run, so no browser pairs an old cached picture with
// marks placed for the new one (Stoney, 2026-12-09: the live music bar sat above a cached picture's bar).
const PICTURES = '2026-12-22c';
// Each picture's size in CSS pixels (the files are 2x), from the capture log.
const SIZES = {
  analytics: [1640, 817],
  commands: [1640, 844],
  editor: [1640, 922],
  loyalty: [1640, 817],
  moderation: [1640, 934],
  music: [1384, 1093],
  pipelines: [1640, 989],
  platforms: [1640, 912],
  widgets: [1640, 922],
} as const satisfies Record<PreviewArea, readonly [number, number]>;
// A page is never taller than the window minus room for its heading (Stoney, 2026-12-09: "make sure they all fit
// within the viewport"): on a wide screen a tall page narrows instead of running off the bottom.
const ROOM = '6rem';
// Room for the tallest edge widget (the feather's banner and holder, 26% of its page) above and below a centered page.
const EDGES = 1.6;

// `fit` is the tallest the page may be, as a CSS length: what is left of the window beside the section's own words.
const props = withDefaults(defineProps<{
  area: PreviewArea;
  widgets?: PlacedWidget[];
  fit?: string;
  // More pictures of the same page, each in another state (<area>-<name>-page.webp), and the one that shows now.
  // The page fades from one to the next, so the picture follows what the screen around it is doing.
  frames?: string[];
  frame?: string;
}>(), {
  widgets: () => [],
  frames: () => [],
  frame: undefined,
  // The widgets on the top and bottom edges add about a third of the page's height; they fit in the window too.
  fit: `calc((100svh - ${ROOM}) / ${EDGES})`,
});

const { t } = useI18n();
const pageStrip = useTemplateRef<HTMLElement>('pageStrip');

useWheelSideways(pageStrip);

const fitWidth = computed(() => {
  const [width, height] = SIZES[props.area];

  return `calc(${props.fit} * ${width / height})`;
});

// The song in the music picture: 1:15 of 3:36 played. It plays on from there and starts over at the end.
const SONG = 216;
const elapsed = ref(75);

useIntervalFn(
  () => {
    elapsed.value = elapsed.value >= SONG
      ? 0
      : elapsed.value + 1;
  },
  1000,
  { immediate: props.area === 'music' },
);

function clock(seconds: number) {
  return `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;
}
</script>

<template>
  <!-- No frame around it: the dashboard page is its own frame (Stoney, 2026-12-09). A glow lights it from behind. -->
  <div class="relative">
    <div aria-hidden="true" class="glow absolute inset-[-6%] -z-10 rounded-full blur-[70px]" />
    <!-- On a phone the page is a wide strip to swipe, so its text stays readable; from md up it fits the column. -->
    <div ref="pageStrip" class="scrollbar-none -mx-6 overflow-x-auto px-6 py-12 md:mx-0 md:overflow-visible md:p-0">
      <div class="relative mx-auto w-[300%] md:w-full md:max-w-(--fit)" :style="{ '--fit': fitWidth }">
        <img
          :src="`/showcase/${area}-page.webp?v=${PICTURES}`"
          :width="SIZES[area][0]"
          :height="SIZES[area][1]"
          :alt="t(`site.home.areas.${area}.caption`)"
          loading="lazy"
          decoding="async"
          draggable="false"
          class="block h-auto w-full select-none rounded-xl"
          data-testid="showcase-image"
        />
        <!-- list-order: as the screen names them; one shows at a time, over the first picture -->
        <img
          v-for="name in frames"
          :key="name"
          :src="`/showcase/${area}-${name}-page.webp?v=${PICTURES}`"
          alt=""
          aria-hidden="true"
          loading="lazy"
          decoding="async"
          draggable="false"
          class="frame absolute inset-0 size-full select-none rounded-xl object-cover object-top"
          :class="{ 'is-on': name === frame }"
          :data-frame="name"
        >
        <!-- The music page's song keeps playing: a live bar and clock over the picture's own (Stoney, 2026-12-09:
             "this one does not progress"). Spots and colors are measured from music-page.webp. -->
        <div v-if="area === 'music'" aria-hidden="true" class="absolute inset-0 @container">
          <div class="player absolute left-[3.6%] top-[32.6%] h-[2.75%] w-[40.6%]">
            <span class="clock left-[1.5%]">{{ clock(elapsed) }}</span>
            <span class="track"><span class="fill" :style="{ width: `${(elapsed / SONG) * 100}%` }" /></span>
          </div>
        </div>
        <div
          v-for="(widget, index) in widgets"
          :key="widget.name"
          class="widget brand-bob absolute select-none"
          :class="widget.place"
          :style="{ ...driftOf(index), width: widgetWidth(widget.name, widget.scene, ZOOM) }"
        >
          <LiveWidget :name="widget.name" :scene="widget.scene" fill />
        </div>
        <!-- Marks on the picture, placed in percent of it, such as a ring around the button a headline promises. -->
        <slot />
      </div>
    </div>
  </div>
</template>

<style scoped>
/* A frame fades in over the page's first picture and out again when another takes its place. */
.frame {
  opacity: 0;
  transition: opacity 450ms ease;
}
.frame.is-on {
  opacity: 1;
}
@media (prefers-reduced-motion: reduce) {
  .frame {
    transition: none;
  }
}
.glow {
  background:
    radial-gradient(ellipse at 30% 40%, color-mix(in srgb, var(--brand-violet) 55%, transparent), transparent 65%),
    radial-gradient(ellipse at 75% 70%, color-mix(in srgb, var(--brand-lime) 22%, transparent), transparent 60%);
}
.widget {
  filter: drop-shadow(0 18px 30px rgba(0, 0, 0, 0.45));
  transition: scale 300ms var(--brand-ease);
}
.widget:hover {
  scale: 1.06;
}
/* Picture colors (music-page.webp): card #181818, track #2f2f2f, played part #e61a3d. */
.player {
  background: #181818;
}
.clock {
  position: absolute;
  top: 50%;
  translate: 0 -50%;
  color: #a1a1a1;
  font-size: 1.15cqi;
  font-variant-numeric: tabular-nums;
}
.track {
  position: absolute;
  top: 50%;
  left: 9.8%;
  right: 1.6%;
  height: 0.4cqi;
  translate: 0 -50%;
  border-radius: 9999px;
  background: #2f2f2f;
}
.fill {
  position: relative;
  display: block;
  height: 100%;
  border-radius: inherit;
  background: #e61a3d;
  transition: width 1s linear;
}
.fill::after {
  content: '';
  position: absolute;
  right: -0.55cqi;
  top: 50%;
  width: 1.1cqi;
  aspect-ratio: 1;
  translate: 0 -50%;
  border: 0.12cqi solid #f5f5f5;
  border-radius: 9999px;
  background: #1b1b1b;
}
@media (prefers-reduced-motion: reduce) {
  .fill {
    transition: none;
  }
}
</style>
