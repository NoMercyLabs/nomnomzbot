<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One outcome in a pair: what the streamer gets, in one line, above the real dashboard page that does it. No card
// around it, since the page is its own frame (Stoney, 2026-12-09). The page lifts and tilts toward the pointer.
import { useI18n } from 'vue-i18n';

import type { PlacedWidget } from './placedWidget';
import type { PreviewArea } from './preview/previewAreas';
import PointList from './PointList.vue';
import RealScreen from './RealScreen.vue';

defineProps<{ area: PreviewArea; widgets: PlacedWidget[] }>();

const { t } = useI18n();
</script>

<template>
  <article :data-feature-group="area" class="group flex min-w-0 flex-col gap-6">
    <div class="flex flex-col gap-2">
      <h3 class="text-balance text-2xl/tight font-extrabold tracking-tight">
        {{ t(`site.home.areas.${area}.headline`) }}
      </h3>
      <PointList :messages="`site.home.areas.${area}.points`" class="text-sm/relaxed text-(--brand-muted)" />
    </div>
    <RealScreen :area="area" :widgets="widgets" class="lift isolate" />
  </article>
</template>

<style scoped>
.lift {
  transition: transform 500ms var(--brand-ease);
}
.group:hover .lift {
  transform: translateY(-6px) rotate(-0.5deg) scale(1.02);
}
@media (prefers-reduced-motion: reduce) {
  .lift {
    transition: none;
  }
}
</style>
