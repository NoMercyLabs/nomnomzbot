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
// a recording of a widget the bot ships (Content/Widgets/Assets/*.vue, scripts/capture-widgets.mjs). Stoney,
// 2026-12-09: the overlay is not the OBS window, so the window is drawn as OBS and the widgets sit inside it.
// On a phone only the preview shows. With reduced motion the loops hold still on their poster frame.
import { usePreferredReducedMotion } from '@vueuse/core';
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

const { t, tm, rt } = useI18n();
const reduced = usePreferredReducedMotion();
const moving = computed(() => reduced.value !== 'reduce');

const list = (key: string): string[] =>
  (tm(`site.home.stage.${key}`) as Parameters<typeof rt>[0][]).map((item) => rt(item));
const menu = computed(() => list('menu'));
const scenes = computed(() => list('sceneList'));
const sources = computed(() => list('sourceList'));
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
      <span v-for="item in menu" :key="item">{{ item }}</span>
    </div>

    <!-- The preview: black around the 16:9 canvas, as OBS draws it. -->
    <div aria-hidden="true" class="preview px-[3%] py-[2%]">
      <div class="canvas relative aspect-video w-full overflow-hidden">
        <div class="backdrop absolute inset-0" />
        <!-- The game capture: a sunset over two hills, drawn in CSS, inset on the backdrop. -->
        <div class="game absolute left-[3%] top-[6%] w-[66%] overflow-hidden">
          <div class="scene aspect-video w-full" />
        </div>
        <video
          class="absolute right-[1.5%] top-[3%] w-[28%]"
          src="/brand/widgets/chat_box.webm"
          poster="/brand/widgets/chat_box.webp"
          :autoplay="moving"
          loop
          muted
          playsinline
        />
        <video
          class="absolute left-[14%] top-[18%] w-[40%]"
          src="/brand/widgets/alerts.webm"
          poster="/brand/widgets/alerts.webp"
          :autoplay="moving"
          loop
          muted
          playsinline
        />
        <img class="absolute bottom-[3%] left-[2%] w-[34%]" src="/brand/widgets/now_playing.webp" alt="" />
        <div class="selected absolute bottom-[3%] right-[1.5%] w-[38%]">
          <video
            class="w-full"
            src="/brand/widgets/goal_bar.webm"
            poster="/brand/widgets/goal_bar.webp"
            :autoplay="moving"
            loop
            muted
            playsinline
          />
          <i class="handle left-0 top-0" /><i class="handle right-0 top-0" />
          <i class="handle bottom-0 left-0" /><i class="handle bottom-0 right-0" />
        </div>
      </div>
    </div>

    <div aria-hidden="true" class="docks hidden grid-cols-[1fr_1.3fr_1.4fr_1fr] gap-1 p-1 md:grid">
      <section class="dock">
        <h4>{{ t('site.home.stage.scenes') }}</h4>
        <p v-for="(scene, index) in scenes" :key="scene" :class="{ picked: index === 2 }">
          {{ scene }}
        </p>
      </section>
      <section class="dock">
        <h4>{{ t('site.home.stage.sources') }}</h4>
        <p v-for="(source, index) in sources" :key="source" class="truncate" :class="{ picked: index === 2 }">
          {{ source }}
        </p>
      </section>
      <section class="dock">
        <h4>{{ t('site.home.stage.mixer') }}</h4>
        <div v-for="(channel, index) in mixer" :key="channel" class="pb-1.5">
          <p class="truncate">{{ channel }}</p>
          <div class="meter"><b :style="{ width: `${levels[index]}%` }" /></div>
        </div>
      </section>
      <section class="dock">
        <h4>{{ t('site.home.stage.controls') }}</h4>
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
