<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one-click promise, shown by doing it: a shelf of overlays beside the OBS window, and each click puts one on
// the stream. It plays itself once, one overlay at a time, so a visitor who only looks still sees the mechanism;
// the first click hands the shelf over. Stoney, 2026-12-22: "you click add it to my OBS, and everything is handled".
import { useIntervalFn, usePreferredReducedMotion } from '@vueuse/core';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { stageWidgets } from './stageWidgets';
import StreamStage from './StreamStage.vue';

const { t } = useI18n();

const names = stageWidgets.map((widget) => widget.name);
// How far each shelf card leans, in degrees.
const LEAN = [-3, 2.5, 2, -2.5];
const reduced = usePreferredReducedMotion();
// With reduced motion nothing plays itself: the stream starts full.
const placed = ref<string[]>(
  reduced.value === 'reduce'
    ? names
    : [],
);
// The overlay the visitor last added or grabbed; until then, and once it is removed, the newest one on the stream.
const picked = ref<string>();
const selected = computed(() =>
  picked.value && placed.value.includes(picked.value)
    ? picked.value
    : placed.value.at(-1));

const { pause } = useIntervalFn(() => {
  const next = names.find((name) => !placed.value.includes(name));

  if (!next) {
    pause();

    return;
  }

  placed.value = [...placed.value, next];
}, 1200);

function toggle(name: string): void {
  pause();
  picked.value = name;

  placed.value = placed.value.includes(name)
    ? placed.value.filter((other) => other !== name)
    : [...placed.value, name];
}
</script>

<template>
  <!-- One screen: the words and the shelf on the left, the OBS window they act on beside them. -->
  <div class="grid items-center gap-8 lg:grid-cols-[27rem_minmax(0,1fr)]" data-stage-demo>
    <StreamStage
      :placed="placed"
      :selected="selected"
      movable
      class="stage mx-auto lg:order-2"
      @select="picked = $event"
    >
      <p
        v-if="placed.length === 0"
        class="absolute inset-x-0 bottom-[8%] mx-auto w-fit rounded-full bg-(--brand-ink)/80 px-4 py-2 text-sm font-bold text-(--brand-paper)"
      >
        {{ t('site.home.oneClick.empty') }}
      </p>
    </StreamStage>

    <div class="flex flex-col gap-4">
      <h2 class="text-balance text-4xl font-extrabold leading-[0.95] tracking-tight">
        {{ t('site.home.oneClick.title') }}
      </h2>
      <p class="text-balance text-(--brand-muted)">{{ t('site.home.oneClick.body') }}</p>
      <h3 class="mt-2 font-extrabold">{{ t('site.home.oneClick.shelf') }}</h3>
      <!-- list-order: the shelf follows the order the overlays land on the stream -->
      <ul class="shelf grid grid-cols-2 gap-x-5 gap-y-3 pb-3">
        <li v-for="(name, index) in names" :key="name">
          <!-- A shelf someone filled by hand: every card leans its own way and straightens under the pointer. -->
          <button
            type="button"
            class="brand-sticker is-lift flex size-full flex-col gap-2 p-2 text-left"
            :style="{ transform: `rotate(${LEAN[index % LEAN.length]}deg)` }"
            :data-shelf-item="name"
            :aria-pressed="placed.includes(name)"
            @click="toggle(name)"
          >
            <!-- The overlay itself is the card: its picture takes most of it, so a visitor sees what they add
                 before the click (Stoney, 2026-12-22: "focus on the component itself"). -->
            <span class="shot block h-[clamp(4.5rem,13svh,8rem)] p-3">
              <img
                :src="`/brand/widgets/${name}.webp`"
                :alt="t(`site.home.oneClick.items.${name}.text`)"
                loading="lazy"
                class="size-full object-contain"
              >
            </span>
            <span class="px-1 font-extrabold">{{ t(`site.home.oneClick.items.${name}.name`) }}</span>
            <span class="pill text-center" :class="{ 'is-on': placed.includes(name) }">
              {{ placed.includes(name) ? t('site.home.oneClick.remove') : t('site.home.oneClick.add') }}
            </span>
          </button>
        </li>
      </ul>
      <p class="text-balance text-xs text-(--brand-muted)">{{ t('site.home.oneClick.note') }}</p>
    </div>
  </div>
</template>

<style scoped>
/* The picture stands on a piece of stream, so a white overlay shows as it does on screen. Its corners follow the
   card's: the card's radius minus its border and padding. */
.shot {
  background: var(--brand-hero);
  border-radius: max(0px, calc(var(--radius-xl) - 4px - 0.5rem));
}
/* The right column of the shelf hangs lower than the left, so the cards do not line up into a grid. */
.shelf > li:nth-child(even) {
  translate: 0 0.75rem;
}
/* A neutral solid pill: the page keeps its pink for the one sign-in action. */
.pill {
  padding: 0.2rem 0.7rem;
  font-size: 0.75rem;
  font-weight: 800;
  border: 2px solid var(--brand-outline);
  border-radius: 999px;
  background: var(--brand-card-fg);
  color: var(--brand-card);
}
/* The OBS window never grows taller than the screen it shares with the words: its height is 0.56 of its width
   (the 16:9 preview) plus about 245px of bars and docks, so the width is capped from the window's height. */
@media (min-width: 1024px) {
  .stage {
    max-width: calc((100svh - 8rem - 245px) / 0.56);
  }
}
.pill.is-on {
  background: transparent;
  color: var(--brand-card-fg);
  border-color: var(--brand-stroke);
}
</style>
