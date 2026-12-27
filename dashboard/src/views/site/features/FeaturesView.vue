<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The features page: everything the bot does, in eight parts named for what a streamer wants to do, each on a screen
// of its own. A new streamer narrows it to what works out of the box; anyone can search it. It makes no request:
// every word is in the words file. Stoney, 2026-12-22: "organize all the features into something that is easy to
// digest".
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import SearchField from '@/components/layout/SearchField.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import { Button } from '@/components/ui/button';

import '../components/brand.css';
import HomeSignIn from '../components/HomeSignIn.vue';
import SiteFooter from '../components/SiteFooter.vue';
import SiteHeader from '../components/SiteHeader.vue';
import { tagHeap } from '../components/tagHeap';
import { featureCatalog, type CatalogGroup } from './components/featureCatalog';
import FeatureGroupSection from './components/FeatureGroupSection.vue';

type Amount = 'all' | 'ready';

const { t } = useI18n();
const query = ref('');
const amount = ref<Amount>('all');

const amounts = computed<{ value: Amount; label: string }[]>(() => [
  { value: 'all', label: t('site.features.filter.all') },
  { value: 'ready', label: t('site.features.filter.ready') },
]);
const wanted = computed(() => query.value.trim().toLocaleLowerCase());

function holds(key: string): boolean {
  return t(key).toLocaleLowerCase().includes(wanted.value);
}

// A part whose own title matches the search keeps all its features; otherwise only the features that match stay.
const parts = computed<CatalogGroup[]>(() =>
  featureCatalog
    .map((group) => {
      const words = `site.features.groups.${group.key}`;
      const whole = holds(`${words}.title`);

      return {
        ...group,
        features: group.features.filter((feature) =>
          (amount.value === 'all' || feature.level === 'ready') &&
          (whole ||
            holds(`${words}.features.${feature.key}.name`) ||
            holds(`${words}.features.${feature.key}.text`))),
      };
    })
    .filter((group) => group.features.length > 0));
const count = computed(() => parts.value.reduce((sum, group) => sum + group.features.length, 0));
</script>

<template>
  <div class="brand brand-snap relative overflow-x-clip">
    <div class="brand-wrap absolute inset-x-0 top-0 z-30 py-6">
      <SiteHeader />
    </div>

    <main>
      <!-- The first screen: what the page is, the two ways to narrow it, and a pile of links to its parts. -->
      <div class="brand-screen">
        <div class="brand-wrap flex flex-col gap-8 pt-16">
          <h1 class="brand-shout max-w-5xl text-balance text-5xl sm:text-7xl">
            {{ t('site.features.titleLead') }}
            <span class="text-(--brand-lime-text)">{{ t('site.features.titleTail') }}</span>
          </h1>
          <p class="max-w-3xl text-balance text-lg text-(--brand-muted)">{{ t('site.features.subtitle') }}</p>

          <div class="flex flex-wrap items-center gap-3">
            <SearchField v-model="query" :placeholder="t('site.features.search.placeholder')" class="max-w-sm" />
            <SegmentedControl v-model="amount" :label="t('site.features.filter.label')" :options="amounts" />
            <p class="text-sm text-(--brand-muted)" aria-live="polite" data-feature-count>
              {{ t('site.features.count', { count }) }}
            </p>
          </div>

          <nav :aria-label="t('site.features.jump')" class="flex max-w-4xl flex-wrap gap-x-5 gap-y-6 pt-4">
            <!-- list-order: the catalog's order, a streamer's road from the first stream to their own builds. -->
            <a
              v-for="(group, index) in parts"
              :key="group.key"
              :href="`#part-${group.key}`"
              class="jump"
              :style="tagHeap(index)"
            >
              <span
                class="block px-4 py-2 text-lg font-extrabold tracking-tight"
                :class="{
                  'brand-print': group.look === 'print',
                  'brand-sticker is-lift': group.look === 'sticker',
                  'brand-ink': group.look === 'ink',
                }"
              >
                {{ t(`site.features.groups.${group.key}.title`) }}
              </span>
            </a>
          </nav>

          <div v-if="parts.length === 0" class="flex flex-col items-start gap-3" data-feature-none>
            <p class="text-lg font-semibold">{{ t('site.features.search.none', { query: query.trim() }) }}</p>
            <Button variant="outline" @click="query = ''">{{ t('site.features.search.clear') }}</Button>
          </div>
        </div>
      </div>

      <!-- list-order: the catalog's order, a streamer's road from the first stream to their own builds. -->
      <FeatureGroupSection
        v-for="(group, index) in parts"
        :key="group.key"
        :group="group"
        :flip="index % 2 === 1"
      />
    </main>

    <!-- The last screen: the closing call in its middle, the footer on its bottom edge. -->
    <div class="brand-screen justify-between gap-12 pb-8">
      <span aria-hidden="true" />
      <section class="brand-wrap">
        <div class="brand-sticker flex -rotate-1 flex-col items-start gap-4 p-8">
          <h2 class="text-balance text-3xl font-extrabold tracking-tight sm:text-5xl">
            {{ t('site.home.cta.title') }}
          </h2>
          <p class="max-w-2xl text-balance text-lg text-(--brand-card-muted)" data-free-note>
            {{ t('site.features.freeNote') }}
          </p>
          <HomeSignIn streamer
                      size="lg"
                      show-note
                      self-host-when-closed
                      class="brand-button"
          />
        </div>
      </section>
      <SiteFooter />
    </div>
  </div>
</template>

<style scoped>
/* A jump link is a small poster in its part's look, not a text link: no underline under its words. */
.jump {
  text-decoration: none;
}
</style>
