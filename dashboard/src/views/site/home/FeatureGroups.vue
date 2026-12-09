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

import FeatureGlow from './FeatureGlow.vue';
import FeatureGroup from './FeatureGroup.vue';
import FeatureLineup from './FeatureLineup.vue';
import FeatureShout from './FeatureShout.vue';
import FeatureSteps from './FeatureSteps.vue';

const { t } = useI18n();
</script>

<template>
  <section id="features" class="flex scroll-mt-6 flex-col gap-20 md:gap-32">
    <h2 class="sr-only">{{ t('site.home.features.title') }}</h2>
    <FeatureShout area="commands" />
    <FeatureGlow area="editor" orbit="widgets" />
    <FeatureLineup
      :cans="[
        { area: 'pipelines', look: 'print', tilt: -3, widgets: ['alerts-print', 'goal_bar-classic', 'alerts-ink'] },
        { area: 'loyalty', look: 'sticker', tilt: 1.5, widgets: ['lucky_feather-ink', 'redemption_alert-print', 'lucky_feather-classic'] },
        {
          area: 'music',
          look: 'ink',
          tilt: 3,
          widgets: ['now_playing-print', 'sr_queue-ink', 'now_playing-classic', 'tts_caption', 'now_playing-ink'],
        },
      ]"
    />
    <FeatureSteps area="moderation" />
    <div class="grid items-start gap-10 md:grid-cols-2">
      <FeatureGroup area="analytics" :widgets="['top_cheerers-print', 'recent_followers-ink']" />
      <FeatureGroup area="platforms" :widgets="['socials-classic', 'event_ticker-print']" />
    </div>
  </section>
</template>
