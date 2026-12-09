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
import { useI18n } from 'vue-i18n';

import LiveWidget from './LiveWidget.vue';
import type { PreviewArea } from './preview/previewAreas';

// `at` picks a spot for each widget by number; without it the widgets take the spots in order.
type Props = {
  area: PreviewArea;
  widgets?: string[];
  at?: number[];
};

const props = withDefaults(defineProps<Props>(), {
  widgets: () => [],
  at: () => [],
});

function spotOf(index: number): string {
  return spots[props.at[index] ?? index] ?? '';
}

const { t } = useI18n();

// Spots around the page edge, each with its own tilt and size, taken in order. On a phone they stay inside the
// swipe strip, so its edge never cuts one off. From md they stay inside the page, as the column fills the window;
// from lg they move out into the window's empty margins, so they cover as little of the page as they can
// (Stoney, 2026-12-09: "why did you stick the widgets on top of visual information when you don't have to").
const spots = [
  '-rotate-6 left-[2%] top-[-10%] w-[30%] md:left-[1%] md:top-[-9%] md:w-[30%] lg:left-[-4%] lg:w-[24%] min-[90rem]:left-[-16%] min-[90rem]:w-[28%]',
  'rotate-[5deg] right-[2%] top-[4%] w-[24%] md:right-[1%] md:top-[12%] md:w-[28%] lg:right-[-2%] lg:w-[24%] min-[90rem]:right-[-18%] min-[90rem]:w-[26%]',
  'rotate-[4deg] left-[28%] bottom-[-14%] w-[26%] md:left-[1%] md:bottom-[8%] md:w-[30%] lg:left-[-4%] lg:w-[24%] min-[90rem]:left-[-18%] min-[90rem]:w-[26%]',
  '-rotate-3 right-[4%] bottom-[-16%] w-[28%] md:right-[1%] md:bottom-[-10%] md:w-[32%] lg:right-[-4%] lg:w-[26%] min-[90rem]:right-[-18%] min-[90rem]:w-[28%]',
  'rotate-2 left-[60%] top-[-12%] w-[22%] md:left-[30%] md:top-auto md:bottom-[-14%] md:w-[28%]',
  '-rotate-2 left-[36%] top-[-13%] w-[20%] md:left-[38%] md:top-[-12%] md:w-[26%]',
];
</script>

<template>
  <!-- No frame around it: the dashboard page is its own frame (Stoney, 2026-12-09). A glow lights it from behind. -->
  <div class="relative">
    <div aria-hidden="true" class="glow absolute inset-[-6%] -z-10 rounded-full blur-[70px]" />
    <!-- On a phone the page is a wide strip to swipe, so its text stays readable; from md up it fits the column. -->
    <div class="scrollbar-none -mx-6 overflow-x-auto px-6 py-12 md:mx-0 md:overflow-visible md:p-0">
      <div class="relative w-[190%] md:w-full">
        <img
          :src="`/showcase/${area}-page.webp`"
          :alt="t(`site.home.areas.${area}.caption`)"
          loading="lazy"
          decoding="async"
          draggable="false"
          class="block h-auto w-full select-none rounded-xl"
          data-testid="showcase-image"
        />
        <div
          v-for="(widget, index) in widgets.slice(0, spots.length)"
          :key="widget"
          class="widget brand-bob absolute select-none"
          :class="spotOf(index)"
          :style="{ animationDelay: `${index * -1.1}s`, animationDuration: `${5 + index}s` }"
        >
          <LiveWidget :name="widget" />
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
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
</style>
