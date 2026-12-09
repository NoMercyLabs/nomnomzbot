<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The lineup build of the Hill reference (Stoney, 2026-12-09): three real dashboard pages fanned out like a hand
// of cards, each named by a sticker in one of the bot's overlay looks. The sticker under the pointer deals its page
// to the front; untouched, the hand turns over on its own.
import { useIntervalFn } from '@vueuse/core';
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useScreenFrom } from '@/composables/useLayout';

import type { PreviewArea } from './preview/previewAreas';
import RealScreen from './RealScreen.vue';

type Can = {
  area: PreviewArea;
  look: 'print' | 'sticker' | 'ink';
  tilt: number;
  // The widgets this page drives, in their different looks; shown around the card at the front.
  widgets: string[];
};

const props = defineProps<{ cans: Can[] }>();

const { t } = useI18n();
const wide = useScreenFrom('tablet');
const front = ref(0);
const held = ref(false);

useIntervalFn(() => {
  if (!held.value) {
    front.value = (front.value + 1) % props.cans.length;
  }
}, 4000);

function hold(index: number): void {
  held.value = true;
  front.value = index;
}

// The front card sits straight; the others fan out behind it, each to its own side.
function fanOf(index: number): Record<string, string> {
  // A phone has no room to fan: the cards lie one under the other.
  if (!wide.value) {
    return {};
  }

  const offset = (index - front.value + props.cans.length) % props.cans.length;
  const tilt = offset === 0
    ? 0
    : (props.cans[index]?.tilt ?? 0);

  return {
    zIndex: `${10 - offset}`,
    transform: `translate(${offset * 6}%, ${offset * -7}%) rotate(${tilt}deg) scale(${1 - offset * 0.05})`,
    // Darker, never see-through: a see-through card washes the page behind it out.
    filter: `brightness(${1 - offset * 0.2})`,
  };
}
</script>

<template>
  <div class="grid items-center gap-12 lg:grid-cols-[20rem_minmax(0,1fr)]" @pointerleave="held = false">
    <div class="flex flex-col gap-5">
      <article
        v-for="(can, index) in cans"
        :key="can.area"
        :data-feature-group="can.area"
        class="label flex flex-col gap-1.5 px-5 py-4"
        :class="[
          can.look === 'print' ? 'brand-print' : '',
          can.look === 'sticker' ? 'brand-sticker' : '',
          can.look === 'ink' ? 'ink' : '',
          front === index ? 'is-front' : '',
        ]"
        :style="{ '--tilt': `${can.tilt}deg` }"
        @pointerenter="hold(index)"
      >
        <h3 class="text-balance text-xl/tight font-extrabold tracking-tight">
          {{ t(`site.home.areas.${can.area}.headline`) }}
        </h3>
        <p class="text-pretty text-sm/relaxed opacity-80">{{ t(`site.home.areas.${can.area}.pitch`) }}</p>
      </article>
    </div>

    <!-- The hand: the first card sets the size, the other two lie on top of it, fanned. -->
    <!-- The back cards shift up to 12% right; below xl there is no window margin to take it, so the hand keeps room. -->
    <div class="relative flex flex-col gap-10 md:mr-[12%] md:mt-16 md:block lg:mt-24 xl:mr-0">
      <div
        v-for="(can, index) in cans"
        :key="can.area"
        class="card"
        :class="index === 0 ? 'relative' : 'relative md:absolute md:inset-0'"
        :style="fanOf(index)"
      >
        <RealScreen :area="can.area" :widgets="front === index || !wide ? can.widgets : []" class="isolate" />
      </div>
    </div>
  </div>
</template>

<style scoped>
.label {
  transform: rotate(var(--tilt));
  transition: transform 300ms var(--brand-ease);
}
.label.is-front {
  transform: rotate(0deg) translateX(0.75rem) scale(1.03);
}
.card {
  transform-origin: 30% 100%;
  transition:
    transform 600ms var(--brand-ease),
    filter 400ms ease;
}
@media (prefers-reduced-motion: reduce) {
  .card,
  .label {
    transition: none;
  }
}
.ink {
  background: #121212;
  color: #ffffff;
  border-radius: var(--radius-xl);
  box-shadow:
    0 0 0 3px var(--brand-shadow),
    0 20px 50px rgba(0, 0, 0, 0.45);
}
</style>
