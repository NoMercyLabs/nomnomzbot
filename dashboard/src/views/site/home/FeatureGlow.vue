<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The glowing-object build of the Fusion and Arm references (Stoney, 2026-12-09): the code panel floats in 3D
// beside the headline with light behind it. The overlays page lies under it, and real widgets written in that
// editor float around both, each in another of its looks.
import { useI18n } from 'vue-i18n';

import type { PreviewArea } from './preview/previewAreas';
import RealScreen from './RealScreen.vue';

defineProps<{ area: PreviewArea; orbit: PreviewArea }>();

const { t } = useI18n();
</script>

<template>
  <article :data-feature-group="area" class="grid items-center gap-16 lg:grid-cols-[0.9fr_1.1fr]">
    <div class="flex flex-col gap-5">
      <h3 class="text-balance text-4xl font-extrabold leading-[0.95] tracking-tight sm:text-6xl">
        {{ t(`site.home.areas.${area}.headline`) }}
      </h3>
      <p class="max-w-[46ch] text-pretty text-lg text-(--brand-muted)">{{ t(`site.home.areas.${area}.pitch`) }}</p>
    </div>
    <div class="stage relative flex flex-col gap-24 py-10">
      <div aria-hidden="true" class="glow absolute inset-[8%] rounded-full blur-[90px]" />
      <RealScreen
        :area="area"
        :widgets="['countdown_timer', 'poll_prediction-print', 'goal_bar-ink']"
        class="panel isolate"
      />
      <section :data-feature-group="orbit" class="flex flex-col gap-6 lg:mr-12">
        <div class="flex max-w-[46ch] flex-col gap-2">
          <h3 class="text-2xl font-extrabold tracking-tight">{{ t(`site.home.areas.${orbit}.headline`) }}</h3>
          <p class="text-pretty text-(--brand-muted)">{{ t(`site.home.areas.${orbit}.pitch`) }}</p>
        </div>
        <RealScreen :area="orbit" :widgets="['alerts', 'socials-print']" class="isolate -rotate-1 lg:-ml-24" />
      </section>
    </div>
  </article>
</template>

<style scoped>
.stage {
  perspective: 1400px;
}
.glow {
  background: radial-gradient(circle, color-mix(in srgb, var(--brand-violet) 70%, transparent), transparent 70%);
}
/* The 3D lean only where there is room for it; on a phone it ran off the right edge. */
@media (min-width: 1024px) {
  .panel {
    transform: rotateY(-16deg) rotateX(8deg) rotateZ(-1deg);
    transition: transform 600ms var(--brand-ease);
  }
  .panel:hover {
    transform: rotateY(-4deg) rotateX(2deg);
  }
}
</style>
