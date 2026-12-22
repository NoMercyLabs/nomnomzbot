<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The loud call to the features page, on a screen of its own after the feature screens: the home page shows a
// handful of what the bot does, and this says so and leads to the rest (Stoney, 2026-12-22: "There should be a
// prominent, bright, and happy go to all the features somewhere on the page."). The lime poster is the one link
// of the screen; the pile under it names the parts of the features page.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import { RouterLink } from 'vue-router';
import ArrowRight from '~icons/nnz/arrow-right';

import { featureCatalog } from '../../features/components/featureCatalog';
import TagPile from './TagPile.vue';

const { t, tm, rt } = useI18n();
// Counted from the features page's own catalog, so the number is never a guess.
const count = featureCatalog.reduce((sum, group) => sum + group.features.length, 0);
const parts = computed(() =>
  (tm('site.home.more.parts') as Parameters<typeof rt>[0][]).map((part) => rt(part)));
</script>

<template>
  <section class="brand-screen" data-more-features>
    <div class="brand-wrap flex flex-col items-center gap-[clamp(1.5rem,5svh,3.5rem)] text-center">
      <h2 class="brand-shout text-balance text-6xl sm:text-[clamp(4rem,14svh,9rem)]">
        {{ t('site.home.more.title') }}
      </h2>
      <p class="max-w-2xl text-balance text-xl text-(--brand-muted)">
        {{ t('site.home.more.text', { count }) }}
      </p>
      <RouterLink to="/features" class="call brand-print brand-bob flex -rotate-2 items-center gap-4 px-8 py-5">
        <span class="text-3xl font-extrabold tracking-tight sm:text-5xl">{{ t('site.home.more.link') }}</span>
        <ArrowRight class="size-10 flex-none sm:size-14" aria-hidden="true" />
      </RouterLink>
      <TagPile :tags="parts" class="max-w-3xl justify-center" />
    </div>
  </section>
</template>

<style scoped>
/* The poster is a link, not a text link: no underline, its own ink type, and it jumps a little when pointed at. */
.call {
  color: var(--brand-ink);
  text-decoration: none;
  transition: scale 200ms var(--brand-ease);
}
.call:hover,
.call:focus-visible {
  scale: 1.06;
}
</style>
