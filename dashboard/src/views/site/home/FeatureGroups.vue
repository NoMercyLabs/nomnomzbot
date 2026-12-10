<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The feature story: every product area, but no two sections built alike (Stoney, 2026-12-09: "it needs to be
// playful, exciting, daring ... the variety in build-ups, in layouts"). Giant type, a glowing 3D object, a lineup of
// tilted cards, a numbered ladder, then two small stickers. All nine areas appear exactly once.
import { useI18n } from 'vue-i18n';

import type { LineupCan, PlacedWidget } from './placedWidget';
import FeatureGlow from './FeatureGlow.vue';
import FeatureGroup from './FeatureGroup.vue';
import FeatureLineup from './FeatureLineup.vue';
import FeatureShout from './FeatureShout.vue';
import FeatureSteps from './FeatureSteps.vue';

const { t } = useI18n();

// Each screen places its own widgets (Stoney, 2026-12-09: "all floating widgets are controlled by one input value,
// this is bad"). Corners and edges hold the pictures; a live widget plays the data of the page it floats on.
// Place and tilt only: every widget's size is its true stream size times one shared zoom (RealScreen).

const cans: LineupCan[] = [
  {
    area: 'pipelines',
    look: 'print',
    tilt: -3,
    widgets: [
      // The hand's rule: widgets sit on the top or bottom edge, in the gap between sections, never over the page.
      { name: 'alerts-print', place: '-rotate-3 left-[4%] top-[-20%]' },
      { name: 'alerts-ink', place: 'rotate-2 right-[4%] top-[-17%]' },
      { name: 'goal_bar-classic', place: 'rotate-2 right-[2%] bottom-[-16%]' },
    ],
  },
  {
    area: 'loyalty',
    look: 'sticker',
    tilt: 1.5,
    widgets: [
      { name: 'lucky_feather-ink', place: '-rotate-6 left-[-2%] top-[-26%]' },
      { name: 'redemption_alert-print', place: 'rotate-[3deg] right-[-2%] bottom-[-32%]' },
    ],
  },
  {
    area: 'music',
    look: 'ink',
    tilt: 3,
    // Both live on the page's own song. The request queue is too tall for an edge; the hero shows it instead.
    widgets: [
      {
        name: 'now_playing-print',
        scene: 'music',
        place: '-rotate-3 left-[-2%] top-[-18%]',
      },
      { name: 'tts_caption', place: '-rotate-2 right-[-2%] bottom-[-12%]' },
    ],
  },
];
// The cheerers board sits on the analytics screen's empty lower left; the short strips hang under the bottom edge.
const analyticsWidgets: PlacedWidget[] = [
  { name: 'top_cheerers-print', place: '-rotate-3 left-[-6%] top-[50%] min-[90rem]:left-[-14%]' },
];
const platformsWidgets: PlacedWidget[] = [
  { name: 'socials-classic', place: 'rotate-2 left-[3%] bottom-[-14%]' },
  { name: 'event_ticker-print', place: '-rotate-1 right-[1%] bottom-[-13%]' },
];
</script>

<template>
  <section id="features" class="flex scroll-mt-6 flex-col gap-24 md:gap-40">
    <h2 class="sr-only">{{ t('site.home.features.title') }}</h2>
    <FeatureShout area="commands" />
    <FeatureGlow area="editor" orbit="widgets" />
    <FeatureLineup :cans="cans" />
    <FeatureSteps area="moderation" />
    <div class="grid items-start gap-10 md:grid-cols-2">
      <FeatureGroup area="analytics" :widgets="analyticsWidgets" />
      <FeatureGroup area="platforms" :widgets="platformsWidgets" />
    </div>
  </section>
</template>
