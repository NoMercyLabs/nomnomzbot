<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The numbered build of the Hill reference ("01", Stoney, 2026-12-09): the moderation ladder as big hollow
// numbers, one step per column, each with who it caught and what the bot did. A step lights up under the pointer.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type { PlacedWidget } from './placedWidget';
import type { PreviewArea } from './preview/previewAreas';
import PointList from './PointList.vue';
import RealScreen from './RealScreen.vue';

// The ticker over the top-left corner; the live chat in the empty band between the settings' labels and their
// controls, playing this section's ladder (Stoney, 2026-12-09: "a ton of empty space we can fill").
const widgets: PlacedWidget[] = [
  { name: 'event_ticker-ink', place: '-rotate-2 left-[10%] top-[-2%]' },
  {
    name: 'chat_box',
    scene: 'moderation',
    place: 'rotate-[2deg] left-[41%] top-[15%]',
  },
];

type Step = {
  text: string;
  sub: string;
  action: string;
  tone?: string;
};

const props = defineProps<{ area: PreviewArea }>();

const { t, tm, rt } = useI18n();
const steps = computed<Step[]>(() =>
  (tm(`site.home.areas.${props.area}.scene.rows`) as Record<keyof Step, Parameters<typeof rt>[0]>[]).map((row) => ({
    text: rt(row.text),
    sub: rt(row.sub),
    action: rt(row.action),
    tone: row.tone
      ? rt(row.tone)
      : undefined,
  })),
);
</script>

<template>
  <article :data-feature-group="area" class="flex flex-col gap-12">
    <div class="flex flex-col gap-4 md:max-w-2xl">
      <h3 class="text-balance text-4xl font-extrabold leading-[0.95] tracking-tight sm:text-6xl">
        {{ t(`site.home.areas.${area}.headline`) }}
      </h3>
      <PointList :messages="`site.home.areas.${area}.points`" class="text-lg text-(--brand-muted)" />
    </div>
    <ol class="grid gap-8 sm:grid-cols-2 lg:grid-cols-4">
      <li v-for="(step, index) in steps" :key="step.text" class="step group flex flex-col gap-3 border-t-4 pt-4">
        <span aria-hidden="true" class="number">{{ String(index + 1).padStart(2, '0') }}</span>
        <span class="text-lg font-extrabold">{{ step.text }}</span>
        <span class="text-sm text-(--brand-muted)">{{ step.sub }}</span>
        <span
          class="flex w-fit items-center gap-2 rounded-full border-[3px] border-(--brand-outline) bg-(--brand-card) px-3 py-1 text-xs font-extrabold uppercase text-(--brand-card-fg)"
        >
          <span v-if="step.tone === 'danger'" aria-hidden="true" class="size-2 rounded-full bg-destructive" />
          {{ step.action }}
        </span>
      </li>
    </ol>
    <!-- The real moderation page, where that ladder is set up. -->
    <RealScreen :area="area" :widgets="widgets" class="isolate lg:mx-16" />
  </article>
</template>

<style scoped>
.step {
  border-color: var(--brand-stroke);
  transition: border-color 300ms ease;
}
.step:hover {
  border-color: var(--brand-lime);
}
.number {
  font-size: clamp(4rem, 8vw, 7rem);
  font-weight: 800;
  line-height: 0.85;
  letter-spacing: -0.05em;
  /* As the hollow headline words: the fill hides the seams where the font's strokes overlap inside a glyph. */
  color: var(--brand-bg);
  -webkit-text-stroke: 4px var(--brand-stroke);
  paint-order: stroke fill;
  transition: color 300ms ease;
}
.step:hover .number {
  color: var(--brand-lime);
  -webkit-text-stroke-color: var(--brand-outline);
}
</style>
