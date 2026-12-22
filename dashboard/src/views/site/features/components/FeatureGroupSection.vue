<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One part of the features page, on a screen of its own: a poster in one of the bot's overlay looks, the part's
// features as a pile of tags to press, and beside them the pressed feature at work on its real dashboard page
// (FeatureStage). Only the pressed feature is explained, in one note with an arrow to its tag, so a part never reads
// as a wall of text (Stoney, 2026-12-22: "very dense ... better split out, better decorated"). A feature for later
// is a hollow tag and says so in the note.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import Check from '~icons/nnz/check';

import PointerArrows from '../../components/PointerArrows.vue';
import type { PointerLink } from '../../components/pointerPath';
import { tagHeap } from '../../components/tagHeap';
import type { CatalogFeature, CatalogGroup } from './featureCatalog';
import FeatureStage from './FeatureStage.vue';

// `flip` puts the poster on the right, so the page swings from side to side as it scrolls.
const props = defineProps<{ group: CatalogGroup; flip?: boolean }>();

const { t } = useI18n();
const choice = ref<string>();
// Always one feature is explained: the pressed one, or the first while none is pressed or a search hid it.
const picked = computed(() =>
  props.group.features.find((feature) => feature.key === choice.value) ?? props.group.features[0]);
// A long pile gets smaller tags, closer together, so the part still fits one window.
const dense = computed(() => props.group.features.length > 6);
// The arrow bows the other way for every next tag. It is drawn again when the list changes, since tags move then.
const links = computed<PointerLink[]>(() =>
  props.group.features.flatMap((feature, index) =>
    feature === picked.value
      ? [
          {
            from: '[data-feature-note]',
            to: `[data-feature="${feature.key}"] [data-aim]`,
            bend: index % 2 === 0
              ? 0.25
              : -0.25,
          },
        ]
      : []));

function pick(feature: CatalogFeature): void {
  choice.value = feature.key;
}

function words(feature: CatalogFeature): string {
  return `site.features.groups.${props.group.key}.features.${feature.key}`;
}
</script>

<template>
  <!-- Clipped: a live overlay's frame is larger than what it shows, and would make the screen taller than the window. -->
  <section :id="`part-${group.key}`" :data-feature-part="group.key" class="brand-screen overflow-clip">
    <div
      class="brand-wrap is-stage grid items-center gap-10 lg:max-[1399px]:grid-cols-2 lg:gap-16"
      :class="flip
        ? 'min-[1400px]:grid-cols-[minmax(0,1.3fr)_minmax(0,0.7fr)]'
        : 'min-[1400px]:grid-cols-[minmax(0,0.7fr)_minmax(0,1.3fr)]'"
    >
      <!-- The picked feature at work, large. On a phone it comes after the words that pick it. -->
      <FeatureStage
        v-if="picked"
        :group="group"
        :picked="picked"
        :flip="flip"
        class="max-lg:order-2"
        :class="{ 'lg:order-2': !flip }"
      />

      <!-- Sizes follow the window's height, so the words stay inside one screen on a low window too. -->
      <div class="relative flex flex-col gap-[clamp(1.25rem,4.4svh,2.5rem)]">
        <header
          class="flex w-fit max-w-lg flex-col gap-[clamp(0.5rem,1.3svh,0.75rem)] px-6 py-[clamp(0.75rem,2.2svh,1.25rem)]"
          :class="[
            flip ? 'rotate-2 lg:self-end' : '-rotate-2',
            {
              'brand-print': group.look === 'print',
              'brand-sticker': group.look === 'sticker',
              'brand-ink': group.look === 'ink',
            },
          ]"
        >
          <h2 class="text-balance text-[clamp(1.75rem,5.3svh,3rem)]/none font-extrabold tracking-tight">
            {{ t(`site.features.groups.${group.key}.title`) }}
          </h2>
          <p class="text-balance text-[clamp(0.875rem,1.8svh,1rem)]/relaxed opacity-80">
            {{ t(`site.features.groups.${group.key}.text`) }}
          </p>
        </header>
        <PointerArrows :links="links" class="max-lg:hidden" />
        <!-- The pile lies over the arrow, so the line runs under the tags it passes and never through their words. -->
        <!-- list-order: the catalog's order: what works out of the box first, then what is for later. -->
        <ul
          class="relative z-20 flex flex-wrap"
          :class="dense
            ? 'gap-x-3 gap-y-[clamp(0.6rem,1.9svh,1.1rem)]'
            : 'gap-x-4 gap-y-[clamp(1rem,3.1svh,1.75rem)]'"
        >
          <li v-for="(feature, index) in group.features" :key="feature.key" :style="tagHeap(index)">
            <button
              type="button"
              class="brand-tag relative py-[clamp(0.3rem,0.9svh,0.5rem)]"
              :class="[
                dense ? 'px-4 text-[clamp(0.8rem,1.75svh,1rem)]' : 'px-5 text-[clamp(0.9rem,2svh,1.125rem)]',
                { 'is-hollow': feature.level === 'more' },
              ]"
              :data-feature="feature.key"
              :data-level="feature.level"
              :aria-pressed="feature === picked"
              @click="pick(feature)"
              @pointerenter="pick(feature)"
              @focus="pick(feature)"
            >
              {{ t(`${words(feature)}.name`) }}
              <i data-aim class="absolute left-1/2 top-full mt-2" />
            </button>
          </li>
        </ul>

        <!-- Every feature's words lie in the same cell and only the pressed one shows, so the note is always as large as
             the longest and nothing on the screen moves when another tag is pressed (Stoney, 2026-12-22: "I'm getting
             layout shift. This is really bad."). -->
        <div
          data-feature-note
          aria-live="polite"
          class="brand-sticker grid w-full max-w-lg p-[clamp(1rem,2.7svh,1.5rem)]"
          :class="flip ? '-rotate-1 self-start' : 'rotate-1 self-end'"
        >
          <!-- list-order: the catalog's order; one shows at a time. -->
          <div
            v-for="feature in group.features"
            :key="feature.key"
            class="col-start-1 row-start-1 flex flex-col gap-[clamp(0.4rem,1.3svh,0.75rem)]"
            :class="{ invisible: feature !== picked }"
          >
            <h3 class="text-balance text-[clamp(1.3rem,3.3svh,1.875rem)]/tight font-extrabold tracking-tight">
              {{ t(`${words(feature)}.name`) }}
            </h3>
            <p class="text-balance text-[clamp(0.95rem,2.2svh,1.25rem)]/relaxed text-(--brand-card-muted)">
              {{ t(`${words(feature)}.text`) }}
            </p>
            <p class="mt-auto flex items-center gap-2 text-sm font-extrabold">
              <Check
                v-if="feature.level === 'ready'"
                class="size-4 flex-none text-(--brand-lime-text)"
                aria-hidden="true"
              />
              {{ t(`site.features.level.${feature.level}`) }}
            </p>
          </div>
        </div>
      </div>
    </div>
  </section>
</template>
