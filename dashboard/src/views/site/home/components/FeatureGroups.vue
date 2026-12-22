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
// playful, exciting, daring ... the variety in build-ups, in layouts"). Giant type, the code editor with its notes,
// a lineup of tilted cards, a chat to moderate, a heat map to point at. Every area appears once, except the
// connections page: its story was OBS, which the first screens already tell (Stoney, 2026-12-22: "we already have
// OBS listed in the first or the second fold ... kind of nah").
import { useI18n } from 'vue-i18n';

import type { LineupCan } from './placedWidget';
import FeatureClick from './FeatureClick.vue';
import FeatureGlow from './FeatureGlow.vue';
import FeatureLineup from './FeatureLineup.vue';
import FeaturePulse from './FeaturePulse.vue';
import FeatureShout from './FeatureShout.vue';
import FeatureSteps from './FeatureSteps.vue';
import SettingsShowcase from './SettingsShowcase.vue';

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
</script>

<template>
  <!-- Each build is one screen of its own (Stoney, 2026-12-22: "every section to have its own viewport space"). -->
  <div id="features">
    <h2 class="sr-only">{{ t('site.home.features.title') }}</h2>
    <section class="brand-screen">
      <div class="brand-wrap flex flex-col gap-8">
        <FeatureShout area="commands" />
        <p class="text-sm text-(--brand-muted)">{{ t('site.home.features.sampleNote') }}</p>
      </div>
    </section>
    <section class="brand-screen">
      <div class="brand-wrap is-stage"><FeatureGlow area="editor" /></div>
    </section>
    <section class="brand-screen">
      <div class="brand-wrap"><SettingsShowcase /></div>
    </section>
    <section class="brand-screen">
      <div class="brand-wrap is-stage"><FeatureClick area="widgets" /></div>
    </section>
    <section class="brand-screen">
      <div class="brand-wrap"><FeatureLineup :cans="cans" /></div>
    </section>
    <section class="brand-screen">
      <div class="brand-wrap"><FeatureSteps area="moderation" /></div>
    </section>
    <section class="brand-screen">
      <div class="brand-wrap"><FeaturePulse area="analytics" /></div>
    </section>
  </div>
</template>
