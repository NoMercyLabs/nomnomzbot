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

import type { PreviewArea } from './preview/previewAreas';
import RealScreen from './RealScreen.vue';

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
      <p class="text-pretty text-lg text-(--brand-muted)">{{ t(`site.home.areas.${area}.pitch`) }}</p>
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
    <RealScreen :area="area" :widgets="['event_ticker-ink', 'chat_box']" class="isolate lg:mx-16" />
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
  color: transparent;
  -webkit-text-stroke: 2px var(--brand-stroke);
  transition: color 300ms ease;
}
.step:hover .number {
  color: var(--brand-lime);
  -webkit-text-stroke-color: var(--brand-outline);
}
</style>
