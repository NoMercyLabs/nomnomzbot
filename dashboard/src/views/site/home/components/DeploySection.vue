<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Self-host or hosted. The license note under the cards must stay visible: earning money with
// NomNomzBot is reserved to NoMercy Labs, while running it for yourself, friends and community is free.
import { useI18n } from 'vue-i18n';
import Check from '~icons/nnz/check';

import SectionHeading from './SectionHeading.vue';

type Option = { id: 'self' | 'hosted'; connect: boolean };

const options: Option[] = [
  { id: 'self', connect: true },
  { id: 'hosted', connect: false },
];
const points: string[] = ['point1', 'point2', 'point3'];
const { t } = useI18n();
</script>

<template>
  <section id="deploy" class="flex scroll-mt-6 flex-col gap-[clamp(1.25rem,3.5svh,3rem)]">
    <SectionHeading
      :title="t('site.home.deploy.title')"
      :description="t('site.home.deploy.subtitle')"
    />
    <!-- Self-host is the lead: a solid sticker. Hosted is not ready yet, so it stays a dashed outline. -->
    <div class="grid items-start gap-8 md:grid-cols-2">
      <article
        v-for="option in options"
        :key="option.id"
        class="flex flex-col gap-4 p-6"
        :class="option.connect
          ? 'brand-sticker -rotate-1'
          : 'rounded-xl border-4 border-dashed border-(--brand-stroke)'"
      >
        <div class="flex items-center justify-between gap-3">
          <h3 class="text-2xl font-extrabold tracking-tight">{{ t(`site.home.deploy.${option.id}.title`) }}</h3>
          <span
            class="rounded-full border-[3px] border-(--brand-outline) px-3 py-0.5 text-xs font-extrabold uppercase"
            :class="option.connect ? 'bg-(--brand-lime) text-(--brand-ink)' : 'text-(--brand-muted)'"
          >{{ t(`site.home.deploy.${option.id}.tag`) }}</span>
        </div>
        <ul class="flex flex-col gap-2">
          <li v-for="point in points" :key="point" class="flex items-start gap-2 text-sm">
            <Check class="mt-0.5 size-4 flex-none text-(--brand-lime-text)" aria-hidden="true" />
            {{ t(`site.home.deploy.${option.id}.${point}`) }}
          </li>
        </ul>
      </article>
    </div>
    <p class="max-w-3xl text-sm text-(--brand-muted)">{{ t('site.home.deploy.note') }}</p>
  </section>
</template>
