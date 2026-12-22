<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// OBS Studio as a streamer sees it: the preview holds a backdrop, the game as an inset capture and the bot's real
// overlays as browser sources; the docks list the scenes, the sources, the mixer and the controls. Every overlay is
// a picture of a widget the bot ships (Content/Widgets/Assets/*.vue, scripts/capture-widgets.mjs). Stoney,
// 2026-12-09: the overlay is not the OBS window, so the window is drawn as OBS and the widgets sit inside it.
// On a phone only the preview shows.
import { computed, ref, useTemplateRef } from 'vue';
import { useI18n } from 'vue-i18n';

import { useBoxSize } from '@/composables/useLayout';
import { usePointerGesture } from '@/lib/canvas/usePointerGesture';

import LiveWidget from '../../components/LiveWidget.vue';
import { widgetWidth } from '../../components/widgetArea';
import { stageWidgets } from './stageWidgets';

// `placed` names the bot overlays on the canvas, oldest first; `selected` is the one with OBS's red frame.
// `movable` lets a mouse drag an overlay over the canvas; touch scrolls the page instead.
const props = withDefaults(defineProps<{
  placed?: string[];
  selected?: string;
  movable?: boolean;
}>(), {
  placed: () => ['now_playing', 'goal_bar', 'alerts', 'chat_box'],
  selected: 'goal_bar',
});

const emit = defineEmits<{ select: [name: string] }>();

type Shift = {
  x: number;
  y: number;
};

type Drag = {
  name: string;
  start: Shift;
};

// A shift is kept in percent of the canvas width (cqw), so a moved overlay keeps its place when the window resizes.
const canvas = useTemplateRef<HTMLElement>('canvas');
const { width } = useBoxSize(canvas);
const pixelsPerUnit = computed(() => width.value / 100);
const shifts = ref<Record<string, Shift>>({});
const gesture = usePointerGesture<Drag>(pixelsPerUnit, {
  move: (drag, step) => {
    shifts.value[drag.name] = {
      x: drag.start.x + step.dx,
      y: drag.start.y + step.dy,
    };
  },
  end: () => undefined,
});

function grab(name: string, event: PointerEvent): void {
  if (!props.movable || event.pointerType !== 'mouse' || pixelsPerUnit.value === 0) return;

  emit('select', name);

  gesture.start(event, {
    name,
    start: shifts.value[name] ?? {
      x: 0,
      y: 0,
    },
  });
}

function shiftOf(name: string): string | undefined {
  const shift = shifts.value[name];

  return shift
    ? `${shift.x}cqw ${shift.y}cqw`
    : undefined;
}

const { t, tm, rt } = useI18n();

const list = (key: string): string[] =>
  (tm(`site.home.stage.${key}`) as Parameters<typeof rt>[0][]).map((item) => rt(item));
const menu = computed(() => list('menu'));
const scenes = computed(() => list('sceneList'));
const shown = computed(() =>
  stageWidgets
    .filter((widget) => props.placed.includes(widget.name))
    .map((widget) => ({
      ...widget,
      width: widgetWidth(widget.name, undefined, widget.zoom),
    })));
// The Sources dock stacks as OBS does: the newest source on top, the fixed ones under the bot's.
const botSources = computed(() =>
  props.placed.slice().reverse().map((name) => ({
    name,
    label: t(`site.home.stage.widgetSources.${name}`),
  })));
const baseSources = computed(() => list('baseSources'));
// The dock holds a row for every overlay the stage can show, so the window keeps its height while sources come
// and go (Stoney, 2026-12-22: "it does not grow or shrink when a source is added or removed").
const spare = computed(() => Math.max(0, stageWidgets.length - botSources.value.length));
const mixer = computed(() => list('mixerList'));
const controls = computed(() => list('controlList'));
// How loud each mixer channel is in the still (percent): desktop audio, the mic, the bot's voice.
const levels = [62, 78, 34];
</script>

<template>
  <figure class="obs relative w-full overflow-hidden rounded-xl text-[11px]" :aria-label="t('site.home.stage.label')">
    <div aria-hidden="true" class="title flex items-center justify-between px-3 py-1.5">
      <span class="truncate">{{ t('site.home.stage.title') }}</span>
      <span class="flex gap-2 pl-3"><i class="dot" /><i class="dot" /><i class="dot" /></span>
    </div>
    <div aria-hidden="true" class="menu hidden gap-4 px-3 py-1 md:flex">
      <!-- list-order: the menu bar copies OBS Studio, whose menu order is fixed -->
      <span v-for="item in menu" :key="item">{{ item }}</span>
    </div>

    <!-- The preview: black around the 16:9 canvas, as OBS draws it. -->
    <div aria-hidden="true" class="preview px-[3%] py-[2%]">
      <div ref="canvas" class="canvas @container relative aspect-video w-full overflow-hidden">
        <div class="backdrop absolute inset-0" />
        <!-- The game capture: a sunset over two hills, drawn in CSS, inset on the backdrop. -->
        <div class="game absolute left-[3%] top-[6%] w-[66%] overflow-hidden">
          <div class="scene aspect-video w-full" />
        </div>
        <!-- The canvas is the stream, so each source is its true size on it (zoom 1), as OBS shows it. -->
        <!-- The webcam, between the chat and the goal: the streamer as a backlit silhouette with a headset, swaying a
             little as they talk (Stoney, 2026-12-09: "a camera mock here", "a normal looking human silhouette"). -->
        <div class="cam absolute right-[2%] top-[47%] aspect-video w-[26%] overflow-hidden">
          <div class="streamer absolute inset-0" aria-hidden="true">
            <i class="shoulders" /><i class="neck" /><i class="head" /><i class="band" />
            <i class="cup left-[35.5%]" /><i class="cup right-[35.5%]" />
          </div>
        </div>
        <!-- list-order: the overlays sit where a streamer placed them on the canvas, not in a reading order -->
        <div
          v-for="widget in shown"
          :key="widget.name"
          :data-stage-widget="widget.name"
          class="absolute"
          :class="[widget.place, { 'selected': widget.name === selected, 'cursor-grab': movable }]"
          :style="{ width: widget.width, translate: shiftOf(widget.name) }"
          @pointerdown="grab(widget.name, $event)"
          @pointermove="gesture.move"
          @pointerup="gesture.end"
          @pointercancel="gesture.end"
        >
          <LiveWidget :name="widget.name" fill />
          <template v-if="widget.name === selected">
            <i class="handle left-0 top-0" /><i class="handle right-0 top-0" />
            <i class="handle bottom-0 left-0" /><i class="handle bottom-0 right-0" />
          </template>
        </div>
        <slot />
      </div>
    </div>

    <div aria-hidden="true" class="docks hidden grid-cols-[1fr_1.3fr_1.4fr_1fr] gap-1 p-1 md:grid">
      <section class="dock">
        <h4>{{ t('site.home.stage.scenes') }}</h4>
        <!-- list-order: a still of OBS; the scenes sit in the order a streamer set, the third is picked -->
        <p v-for="(scene, index) in scenes" :key="scene" :class="{ picked: index === 2 }">
          {{ scene }}
        </p>
      </section>
      <section class="dock" data-stage-sources>
        <h4>{{ t('site.home.stage.sources') }}</h4>
        <!-- list-order: a still of OBS; sources show in stacking order, the selected one is picked -->
        <p
          v-for="source in botSources"
          :key="source.name"
          :data-stage-source="source.name"
          class="truncate"
          :class="{ picked: source.name === selected }"
        >
          {{ source.label }}
        </p>
        <!-- list-order: a still of OBS; the fixed sources stay in their stacking order -->
        <p v-for="source in baseSources" :key="source" class="truncate">
          {{ source }}
        </p>
        <p v-for="row in spare" :key="row" data-stage-spare>&nbsp;</p>
      </section>
      <section class="dock">
        <h4>{{ t('site.home.stage.mixer') }}</h4>
        <!-- list-order: each channel is paired by place with its level in the still -->
        <div v-for="(channel, index) in mixer" :key="channel" class="pb-1.5">
          <p class="truncate">{{ channel }}</p>
          <div class="meter"><b :style="{ width: `${levels[index]}%` }" /></div>
        </div>
      </section>
      <section class="dock">
        <h4>{{ t('site.home.stage.controls') }}</h4>
        <!-- list-order: the controls copy OBS Studio, whose button order is fixed; the first is live -->
        <p v-for="(control, index) in controls" :key="control" class="control" :class="{ live: index === 0 }">
          {{ control }}
        </p>
      </section>
    </div>
    <div aria-hidden="true" class="statusbar px-3 py-1 text-right">
      <i class="rec" /> {{ t('site.home.stage.status') }}
    </div>
  </figure>
</template>

<style scoped>
/* OBS Studio's dark theme. theme-exempt: these copy a third-party app's window, not the brand. */
.obs {
  --obs-window: #1d1f26;
  --obs-dock: #272a33;
  --obs-line: #3c404d;
  --obs-text: #d0d2d9;
  --obs-pick: #284cb8;
  --obs-red: #e43b3b;
  background: var(--obs-window);
  color: var(--obs-text);
  box-shadow: 0 30px 80px -20px rgb(0 0 0 / 0.6), 0 0 0 1px var(--obs-line);
}
.title {
  background: #15161b;
}
.dot {
  width: 9px;
  height: 9px;
  border-radius: 50%;
  background: var(--obs-line);
}
.menu {
  border-bottom: 1px solid var(--obs-line);
}
.preview {
  background: #000;
}
.backdrop {
  background:
    radial-gradient(circle at 80% 20%, #3b2a6e 0, transparent 45%),
    radial-gradient(circle at 15% 90%, #5b1d4f 0, transparent 40%),
    #14101f;
}
.game {
  border: 3px solid #0b0b10;
  border-radius: 6px;
  box-shadow: 0 10px 30px rgb(0 0 0 / 0.5);
}
.cam {
  border: 3px solid #0b0b10;
  border-radius: 6px;
  box-shadow: 0 10px 30px rgb(0 0 0 / 0.5);
  /* A dim room lit by a purple key light and a warm lamp behind. */
  background:
    radial-gradient(circle at 82% 22%, rgb(255 190 120 / 0.45) 0, transparent 28%),
    radial-gradient(circle at 18% 30%, rgb(160 110 255 / 0.5) 0, transparent 45%),
    linear-gradient(#2a2140, #15111f);
}
/* Backlit by the room, so the streamer is a dark shape with a soft rim of the key light. */
.streamer {
  transform-origin: 50% 100%;
  animation: streamer-sway 5s ease-in-out infinite;
}
.streamer i {
  position: absolute;
  display: block;
}
.streamer .shoulders,
.streamer .neck,
.streamer .head {
  background: #0d0a14;
  box-shadow: -1px -1px 3px rgb(170 120 255 / 0.6);
}
.streamer .shoulders {
  left: 22%;
  right: 22%;
  bottom: -6%;
  height: 36%;
  border-radius: 50% 50% 0 0 / 70% 70% 0 0;
}
.streamer .neck {
  left: 45%;
  right: 45%;
  bottom: 26%;
  height: 14%;
  box-shadow: none;
}
.streamer .head {
  left: 39.5%;
  right: 39.5%;
  top: 22%;
  height: 46%;
  border-radius: 48% 48% 46% 46%;
}
/* The headset band over the head, and its two ear cups with a pink rim. */
.streamer .band {
  left: 37.5%;
  right: 37.5%;
  top: 18%;
  height: 30%;
  border: 3px solid #0d0a14;
  border-bottom: 0;
  border-radius: 50% 50% 0 0 / 100% 100% 0 0;
}
.streamer .cup {
  top: 40%;
  width: 4.5%;
  height: 14%;
  border-radius: 999px;
  background: #1c1726;
  border: 1px solid #ff2d6f;
}
@keyframes streamer-sway {
  0%, 100% { rotate: 0deg; translate: 0 0; }
  35% { rotate: -1.5deg; translate: -1% 0; }
  70% { rotate: 1deg; translate: 1% -0.5%; }
}
@media (prefers-reduced-motion: reduce) {
  .streamer {
    animation: none;
  }
}
/* The picked source gets OBS's red frame with a square at each corner. */
.selected {
  outline: 1.5px solid var(--obs-red);
}
.handle {
  position: absolute;
  width: 6px;
  height: 6px;
  margin: -3px;
  background: var(--obs-red);
}
.dock {
  min-width: 0;
  padding: 4px;
  background: var(--obs-dock);
  border-radius: 4px;
}
.dock h4 {
  padding: 2px 4px 4px;
  font-weight: 600;
}
.dock p {
  padding: 2px 6px;
  border-radius: 2px;
}
.dock p.picked {
  background: var(--obs-pick);
  color: #fff;
}
.meter {
  height: 5px;
  margin: 2px 6px 0;
  background: #15161b;
}
.meter b {
  display: block;
  height: 100%;
  background: linear-gradient(90deg, #4cbb17 0 70%, #e5c100 70% 88%, var(--obs-red) 88%);
}
.control {
  margin-bottom: 3px;
  text-align: center;
  background: var(--obs-line);
}
.control.live {
  background: #5a2a2a;
  color: #fff;
}
.statusbar {
  border-top: 1px solid var(--obs-line);
}
.rec {
  display: inline-block;
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: var(--obs-red);
}
.scene {
  background:
    radial-gradient(circle at 30% 42%, #ffd36e 0 6%, transparent 6.3%),
    radial-gradient(ellipse 70% 40% at 20% 100%, #2b1b55 0 98%, transparent 100%),
    radial-gradient(ellipse 80% 45% at 85% 100%, #3d2470 0 98%, transparent 100%),
    linear-gradient(#7b3fe4, #ff6f91 70%, #ffb36e);
}
</style>
