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
import RealScreen from './RealScreen.vue';

defineProps<{ area: PreviewArea }>();

const { t, tm, rt } = useI18n();
const words = computed(() => (tm('site.home.shout') as Parameters<typeof rt>[0][]).map((word) => rt(word)));
</script>

<template>
  <article :data-feature-group="area" class="grid gap-10 lg:grid-cols-[minmax(0,1fr)_22rem] lg:items-end">
    <p aria-hidden="true" class="shout select-none">
      <span v-for="(word, index) in words" :key="word" class="block" :class="index % 2 === 1 ? 'hollow' : ''">
        {{ word }}
      </span>
    </p>
    <div class="flex flex-col gap-4">
      <h3 class="text-balance text-3xl font-extrabold tracking-tight">{{ t(`site.home.areas.${area}.headline`) }}</h3>
      <p class="text-pretty text-(--brand-muted)">{{ t(`site.home.areas.${area}.pitch`) }}</p>
    </div>
    <!-- The real commands page under the words, unframed: the page is its own frame. -->
    <RealScreen
      :area="area"
      :widgets="['chat_box-print', 'chat_box-ink', 'chat_box-classic']"
      :at="[0, 1, 4]"
      class="isolate lg:col-span-2 lg:mx-8"
    />
  </article>
</template>

<style scoped>
.shout {
  font-size: clamp(3rem, 7.2vw, 6.75rem);
  min-width: 0;
  font-weight: 800;
  line-height: 0.86;
  letter-spacing: -0.05em;
  text-transform: uppercase;
}
.hollow {
  color: transparent;
  -webkit-text-stroke: 2px var(--brand-stroke);
}
</style>
