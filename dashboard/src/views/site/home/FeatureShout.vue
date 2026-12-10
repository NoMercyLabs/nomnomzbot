<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One outcome told in giant type, edge to edge: the words stack solid and outlined, and the live chat sticker is
// slapped across them. The poster build of the GenCell reference Stoney sent (2026-12-09).
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type { PreviewArea } from './preview/previewAreas';
import PointList from './PointList.vue';
import RealScreen from './RealScreen.vue';

defineProps<{ area: PreviewArea }>();

const { t, tm, rt } = useI18n();
const words = computed(() => (tm('site.home.shout') as Parameters<typeof rt>[0][]).map((word) => rt(word)));
</script>

<template>
  <article :data-feature-group="area" class="grid gap-10 lg:grid-cols-[minmax(0,1.5fr)_minmax(22rem,1fr)] lg:items-end lg:gap-16">
    <!-- The words size from their own column, so the longest word (Dutch "COMMANDO'S.") never runs into the text. -->
    <p aria-hidden="true" class="shout select-none @container">
      <span v-for="(word, index) in words" :key="word" class="block" :class="index % 2 === 1 ? 'hollow' : ''">
        {{ word }}
      </span>
    </p>
    <!-- The words take their own width; the text sits at the right end of the row, a readable line wide. -->
    <div class="flex max-w-xl flex-col gap-4 lg:justify-self-end lg:pb-4">
      <h3 class="text-balance text-3xl font-extrabold tracking-tight min-[112.5rem]:text-5xl">
        {{ t(`site.home.areas.${area}.headline`) }}
      </h3>
      <PointList :messages="`site.home.areas.${area}.points`" class="text-(--brand-muted) min-[112.5rem]:text-xl" />
    </div>
    <!-- The real commands page under the words, unframed: the page is its own frame. -->
    <RealScreen
      :area="area"
      :widgets="[{ name: 'chat_box-classic', scene: 'commands', place: 'rotate-2 right-[3%] bottom-[-6%]' }]"
      class="isolate lg:col-span-2 lg:mx-8"
    />
  </article>
</template>

<style scoped>
.shout {
  min-width: 0;
}
.shout > span {
  font-size: min(6.75rem, 13.5cqi);
  font-weight: 800;
  line-height: 0.86;
  letter-spacing: -0.05em;
  text-transform: uppercase;
}
/* The fill in the page color paints over the inner half of a double-width stroke, so the outline shows only the
   letter's edge, not the seams where the font's strokes overlap inside M, A, N and D. */
.hollow {
  color: var(--brand-bg);
  -webkit-text-stroke: 4px var(--brand-stroke);
  paint-order: stroke fill;
}
</style>
