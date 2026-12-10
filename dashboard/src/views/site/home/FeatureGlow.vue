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

import type { PlacedWidget } from './placedWidget';
import type { PreviewArea } from './preview/previewAreas';
import PointList from './PointList.vue';
import RealScreen from './RealScreen.vue';

defineProps<{ area: PreviewArea; orbit: PreviewArea }>();

// The editor screen: a timer over the top-left corner, a poll on the right edge, a goal under the bottom-left corner.
const editorWidgets: PlacedWidget[] = [
  { name: 'countdown_timer', place: '-rotate-6 left-[2%] top-[-10%] md:left-[1%] md:top-[-9%] lg:left-[-4%]' },
  { name: 'poll_prediction-print', place: 'rotate-[5deg] right-[2%] top-[-34%] min-[90rem]:right-[-12%] min-[90rem]:top-[10%] min-[112.5rem]:right-[-6%]' },
  { name: 'goal_bar-ink', place: 'rotate-[4deg] left-[28%] bottom-[-14%] md:left-[1%] md:bottom-[-8%] lg:left-[-4%]' },
];
// The widgets screen: the widget it shows, running along its bottom edge.
const orbitWidgets: PlacedWidget[] = [
  // The page shows the Event Ticker in the Sticker theme, so the ticker itself runs under it, on the page's events.
  { name: 'event_ticker', place: '-rotate-2 left-[4%] bottom-[-12%] md:bottom-[-10%]' },
];

const { t } = useI18n();
</script>

<template>
  <article :data-feature-group="area" class="grid items-center gap-16 lg:grid-cols-[0.9fr_1.1fr]">
    <div class="flex flex-col gap-5">
      <h3 class="text-balance text-4xl font-extrabold leading-[0.95] tracking-tight sm:text-6xl">
        {{ t(`site.home.areas.${area}.headline`) }}
      </h3>
      <PointList :messages="`site.home.areas.${area}.points`" class="max-w-[46ch] text-lg text-(--brand-fg)" />
    </div>
    <div class="stage relative flex flex-col gap-24 py-10">
      <div aria-hidden="true" class="glow absolute inset-[8%] rounded-full blur-[90px]" />
      <RealScreen
        :area="area"
        :widgets="editorWidgets"
        class="panel isolate"
      />
      <section :data-feature-group="orbit" class="flex flex-col gap-6 lg:mr-12">
        <div class="flex max-w-[46ch] flex-col gap-2">
          <h3 class="text-2xl font-extrabold tracking-tight">{{ t(`site.home.areas.${orbit}.headline`) }}</h3>
          <!-- Full text color: the muted one fails contrast on the violet glow behind this block. -->
          <PointList :messages="`site.home.areas.${orbit}.points`" class="text-(--brand-fg)" />
        </div>
        <RealScreen :area="orbit" :widgets="orbitWidgets" class="isolate -rotate-1 lg:-ml-24">
          <!-- The one click the headline promises: "Add to scene" in the overlay's OBS dialog, where the bot puts the
               overlay into OBS itself (Stoney, 2026-12-09: "use the REAL one click showcase"). -->
          <div aria-hidden="true" class="click-ring absolute left-[53.8%] top-[75.2%] h-[4.8%] w-[8.8%] rounded-full" />
          <span
            aria-hidden="true"
            class="click-tag absolute left-[65%] top-[74.6%] rotate-3 rounded-full px-3 py-1 text-sm font-extrabold"
          >{{ t('site.home.areas.widgets.click') }}</span>
        </RealScreen>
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
/* Lime is this page's loud mark; here it points at the single action the headline is about. */
.click-ring {
  box-shadow: 0 0 0 3px var(--brand-lime), 0 0 24px color-mix(in srgb, var(--brand-lime) 60%, transparent);
  animation: click-pulse 2.4s ease-in-out infinite;
}
.click-tag {
  background: var(--brand-lime);
  color: var(--brand-ink);
  border: 2px solid var(--brand-ink);
  box-shadow: 3px 3px 0 var(--brand-ink);
}
@keyframes click-pulse {
  50% { box-shadow: 0 0 0 5px var(--brand-lime), 0 0 36px color-mix(in srgb, var(--brand-lime) 75%, transparent); }
}
@media (prefers-reduced-motion: reduce) {
  .click-ring {
    animation: none;
  }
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
