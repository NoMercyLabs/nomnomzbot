<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What the bot connects with, on a screen of its own (Stoney, 2026-12-22: "we connect with way much more than just
// Spotify, Discord, YouTube, Azure, and OBS"). The names stand in piles by purpose, each under a leaning label,
// loose over the screen. Every name has its own code in server/src; the words file holds the list.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import TagPile from './TagPile.vue';

type Group = { label: string; names: string[] };

// How each pile leans, and how far it sits off the line, in px.
const LEAN = [[-2, 0], [1.5, 18], [-1, -8], [2, 14], [-1.5, 4], [1, -10], [-2, 12]] as const;

const { t, tm, rt } = useI18n();

type Words = { label: Parameters<typeof rt>[0]; names: Parameters<typeof rt>[0][] };

const groups = computed<Group[]>(() =>
  (tm('site.home.integrations.groups') as Words[]).map((group) => ({
    label: rt(group.label),
    names: group.names.map((name) => rt(name)),
  })));

function lie(index: number) {
  const [lean, drop] = LEAN[index % LEAN.length] ?? [0, 0];

  return { rotate: `${lean}deg`, translate: `0 ${drop}px` };
}
</script>

<template>
  <section id="integrations" class="brand-screen" data-connects>
    <div class="brand-wrap flex flex-col items-center gap-[clamp(1.5rem,6svh,4rem)]">
      <h2
        class="max-w-4xl text-balance text-center text-4xl font-extrabold leading-[0.95] tracking-tight
          sm:text-[clamp(2.5rem,7svh,3.75rem)]"
      >
        {{ t('site.home.integrations.title') }}
      </h2>
      <!-- list-order: by purpose, from where you stream to what you wire up yourself -->
      <ul class="flex max-w-5xl flex-wrap justify-center gap-x-12 gap-y-[clamp(1.25rem,5svh,3rem)]">
        <li
          v-for="(group, index) in groups"
          :key="group.label"
          class="flex flex-col items-start gap-3"
          :style="lie(index)"
          data-connect-group
        >
          <p class="brand-shout text-lg">{{ group.label }}</p>
          <TagPile :tags="group.names" class="[&>li]:text-base" />
        </li>
      </ul>
    </div>
  </section>
</template>
