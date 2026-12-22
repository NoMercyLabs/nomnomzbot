<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one click, on the real page: the overlay's own dashboard page with a ring around "Add to scene", where the
// bot puts the overlay into OBS itself (Stoney, 2026-12-09: "use the REAL one click showcase"). The page stands on
// the left and the words on the right. The space around it sells the click (Stoney, 2026-12-22: "wasting space that
// we can dress up with more incentive for choosing our bot"): a note with the steps the bot takes off your hands,
// struck out, points at those steps in the real dialog; a poster points at the one button; and the same overlay
// floats under the page in three of its looks. All of it stands free, joined by drawn arrows.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import LiveWidget from '../../components/LiveWidget.vue';
import PointerArrows from '../../components/PointerArrows.vue';
import type { PointerLink } from '../../components/pointerPath';
import type { PreviewArea } from '../preview/previewAreas';
import { driftOf } from './drift';
import PointList from './PointList.vue';
import RealScreen from './RealScreen.vue';

const props = defineProps<{ area: PreviewArea }>();

// One goal bar in three looks. Each leans its own way and hangs at its own height, in px, under the page.
const LOOKS = [
  {
    name: 'goal_bar',
    tilt: -4,
    drop: 0,
  },
  {
    name: 'goal_bar-ink',
    tilt: 3,
    drop: 34,
  },
  {
    name: 'goal_bar-classic',
    tilt: -2,
    drop: 6,
  },
];
// The hand-work note points at the dialog's own "Steps in OBS"; the poster points at "Add to scene".
const links: PointerLink[] = [
  {
    from: '[data-by-hand]',
    to: '[data-aim="steps"]',
    bend: 0.3,
  },
  {
    from: '[data-by-bot]',
    to: '[data-aim="button"]',
    bend: -0.3,
  },
];

const { t, tm, rt } = useI18n();

const steps = computed(() =>
  (tm(`site.home.areas.${props.area}.byHand.steps`) as Parameters<typeof rt>[0][]).map((step) => rt(step)));
</script>

<template>
  <!-- A phone stacks the parts; from lg up they stand free around the picture, on a grid only they can see. -->
  <article
    :data-feature-group="area"
    class="relative flex flex-col gap-6 lg:grid lg:grid-cols-[minmax(0,1fr)_minmax(0,0.34fr)] lg:grid-rows-[auto_auto_auto]
      lg:items-center lg:gap-x-10 lg:gap-y-0"
  >
    <PointerArrows :links="links" class="max-lg:hidden" />
    <RealScreen
      :area="area"
      fit="calc(100svh - 14rem)"
      class="isolate -rotate-1 lg:col-start-1 lg:row-span-3 lg:row-start-1"
    >
      <div aria-hidden="true" class="click-ring absolute left-[53.8%] top-[75.2%] h-[4.8%] w-[8.8%] rounded-full" />
      <i aria-hidden="true" data-aim="steps" class="absolute left-[40%] top-[52%] size-0" />
      <i aria-hidden="true" data-aim="button" class="absolute left-[64%] top-[77.6%] size-0" />
    </RealScreen>
    <div
      class="brand-sticker relative z-20 w-fit max-w-68 px-4 py-3 lg:col-start-1 lg:row-start-1 lg:-mt-14
        lg:ml-[3%] lg:-rotate-3 lg:self-start"
      data-by-hand
    >
      <p class="brand-shout text-sm">{{ t(`site.home.areas.${area}.byHand.label`) }}</p>
      <!-- list-order: the steps in the order OBS asks for them -->
      <ol class="mt-1.5 flex flex-col gap-0.5 text-sm text-(--brand-card-muted)">
        <li v-for="step in steps" :key="step" class="line-through">{{ step }}</li>
      </ol>
    </div>
    <div class="flex flex-col gap-4 max-lg:order-first lg:col-start-2 lg:row-span-2 lg:row-start-1">
      <h3
        class="text-balance text-4xl font-extrabold leading-[0.95] tracking-tight sm:text-5xl
          lg:text-[clamp(2.25rem,6svh,4rem)]"
      >
        {{ t(`site.home.areas.${area}.headline`) }}
      </h3>
      <PointList :messages="`site.home.areas.${area}.points`" class="text-base text-(--brand-fg) sm:text-lg" />
    </div>
    <div
      class="brand-print relative z-20 w-fit px-4 py-3 lg:col-start-2 lg:row-start-3 lg:-ml-6 lg:rotate-3"
      data-by-bot
    >
      <p class="brand-shout text-sm">{{ t(`site.home.areas.${area}.byBot.label`) }}</p>
      <p class="mt-1 text-balance text-2xl/tight font-extrabold">
        {{ t(`site.home.areas.${area}.byBot.text`) }}
      </p>
    </div>
    <div
      class="relative z-20 flex flex-wrap items-start gap-4 lg:col-start-1 lg:row-start-3 lg:-mb-20 lg:ml-[4%]
        lg:flex-nowrap lg:self-end"
      data-looks
    >
      <p class="brand-shout w-fit flex-none -rotate-3 text-lg lg:mt-10">{{ t(`site.home.areas.${area}.looks`) }}</p>
      <!-- list-order: the looks in the order the theme picker lists them -->
      <div
        v-for="(look, index) in LOOKS"
        :key="look.name"
        aria-hidden="true"
        class="brand-bob w-56 min-w-0 lg:w-[25%] lg:flex-none"
        :style="{ ...driftOf(index), marginTop: `${look.drop}px`, transform: `rotate(${look.tilt}deg)` }"
      >
        <LiveWidget :name="look.name" fill />
      </div>
    </div>
  </article>
</template>

<style scoped>
/* Lime is this page's loud mark; here it points at the single action the headline is about. */
.click-ring {
  box-shadow: 0 0 0 3px var(--brand-lime), 0 0 24px color-mix(in srgb, var(--brand-lime) 60%, transparent);
  animation: click-pulse 2.4s ease-in-out infinite;
}
@keyframes click-pulse {
  50% { box-shadow: 0 0 0 5px var(--brand-lime), 0 0 36px color-mix(in srgb, var(--brand-lime) 75%, transparent); }
}
@media (prefers-reduced-motion: reduce) {
  .click-ring {
    animation: none;
  }
}
</style>
