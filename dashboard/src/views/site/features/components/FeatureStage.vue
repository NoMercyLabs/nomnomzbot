<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The picked feature at work: the real dashboard page that runs it, filled with the sample channel, large (Stoney,
// 2026-12-22: "It should actually show the full feature at work"). The pictures are taken from the real pages by
// scripts/capture-showcase.mjs (public/showcase/features/<key>.webp). One live overlay of the part floats on the
// corner, running as on stream.
import { useEventListener, useIntersectionObserver, usePreferredReducedMotion } from '@vueuse/core';
import { computed, ref, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useBoxSize, useScreenFrom } from '@/composables/useLayout';
import { lookup } from '@/lib/array';

import LiveWidget from '../../components/LiveWidget.vue';
import { askFor, FRAME, frameAddress, isReadyNote, PHONE_FRAME } from '../preview/featureFrame';
import type { CatalogFeature, CatalogGroup } from './featureCatalog';
import pictures from './featurePictures.json';

// Raise it with every capture run, so no browser keeps an old picture.
const PICTURES = '2026-12-22d';

const props = defineProps<{
  group: CatalogGroup;
  picked: CatalogFeature;
  flip?: boolean;
}>();

const { t } = useI18n();

function has(feature: CatalogFeature): boolean {
  return lookup(pictures, feature.key) !== undefined;
}

// A feature whose page can run live in the frame. One that lives in a dialog (the gallery, a stream recap) or in the
// code editor shows its picture only: a path alone does not open it.
const STILL = ['gallery', 'recap', 'codeEditor'];

function runs(feature: CatalogFeature): boolean {
  return has(feature) && !STILL.includes(feature.key);
}

// A part far from the screen fetches the picture of its picked feature only. Once the part comes near, it fetches
// them all, so a pick finds its picture ready (Stoney, 2026-12-22: "images are not preloaded and pop in instead of
// nicely animating").
const near = ref(false);

const shown = computed(() =>
  props.group.features.filter((feature) =>
    has(feature) && (near.value || feature === props.picked)));

// The stage fades to a picked picture only when that picture has loaded; until then the one before it stays.
const loaded = ref<string[]>([]);
const showing = ref(props.picked.key);

function isReady(feature: CatalogFeature): boolean {
  return !has(feature) || loaded.value.includes(feature.key);
}

function markLoaded(key: string): void {
  loaded.value = [...loaded.value, key];
}

watch([() => props.picked, loaded], ([feature]) => {
  if (isReady(feature)) {
    showing.value = feature.key;
  }
});

// A picture has the scale of the live page: its own width against the frame's, never stretched to fill (Stoney,
// 2026-12-22: "remove the zoomed in dashboard images"). A page lies in the top left corner, as the live page does;
// a dialog is narrower than a page and lies in the middle.
// A narrow screen gets a frame the size of a phone, and each live page has a second picture of its phone layout
// (<key>.phone.webp). A feature with no live page keeps its one picture there, in the middle.
const wide = useScreenFrom('sidebar');
const size = computed(() =>
  wide.value
    ? FRAME
    : PHONE_FRAME);

function ofPhone(feature: CatalogFeature): boolean {
  return !wide.value && runs(feature);
}

function sourceOf(feature: CatalogFeature): string {
  const kind = ofPhone(feature)
    ? '.phone'
    : '';

  return `/showcase/features/${feature.key}${kind}.webp?v=${PICTURES}`;
}

function widthOf(feature: CatalogFeature): number {
  if (ofPhone(feature))
    return 1;

  const [own = size.value.width] = lookup(pictures, feature.key) ?? [];

  return Math.min(1, own / size.value.width);
}

function placeOf(feature: CatalogFeature) {
  const still = !wide.value && !runs(feature);

  return still || widthOf(feature) < 0.9
    ? 'dialog'
    : 'page';
}

function shareOf(feature: CatalogFeature): string {
  return `${Math.round(widthOf(feature) * 10000) / 100}%`;
}

// The page itself runs live in a frame over its picture, so the reader can click through it (Stoney, 2026-12-22:
// "why did things get all static?"). The frame starts when the part comes near the screen, at the feature picked
// then; a later pick moves the same frame to the new page, so nothing loads twice. The picture stands in until the
// page has drawn, and stays the whole show where the page cannot run: no picture means no page, and reduced motion
// keeps the still.
const stage = useTemplateRef<HTMLElement>('stage');
const frame = useTemplateRef<HTMLIFrameElement>('frame');
const { width } = useBoxSize(stage);
const reduced = usePreferredReducedMotion();
const started = ref<string>();
const drawn = ref(false);
// The feature whose page the frame shows now. A pick shows its picture first and the page once it has moved.
const framed = ref<string>();
const live = computed(() => near.value && reduced.value !== 'reduce' && runs(props.picked));
const onPage = computed(() => drawn.value && framed.value === props.picked.key);

const { stop } = useIntersectionObserver(stage, ([entry]) => {
  if (!entry?.isIntersecting) return;

  near.value = true;
  stop();
}, { threshold: 0, rootMargin: '60% 0px 60% 0px' });

watch(live, (on) => {
  started.value ??= on
    ? props.picked.key
    : undefined;
}, { immediate: true });

useEventListener(window, 'message', (event: MessageEvent<{ nnzFeatureReady?: boolean } | null>) => {
  if (event.source !== frame.value?.contentWindow || !isReadyNote(event)) return;

  drawn.value = true;
  framed.value = started.value;
});

// The page needs a moment to draw after it moves; its picture covers that moment.
const settleMs = 700;

watch(() => props.picked, (feature) => {
  if (!drawn.value || !runs(feature)) return;

  frame.value?.contentWindow?.postMessage(askFor(feature.key), location.origin);

  window.setTimeout(() => {
    framed.value = feature.key;
  }, settleMs);
});
</script>

<template>
  <div class="relative" data-feature-stage>
    <div aria-hidden="true" class="glow absolute inset-[-6%] -z-10 rounded-full blur-[70px]" />
    <!-- Every picture lies in one frame of one shape, so the screen does not move when another feature is picked. -->
    <div
      ref="stage"
      class="frame relative mx-auto overflow-clip rounded-xl max-lg:max-w-sm"
      :class="flip ? 'rotate-1' : '-rotate-1'"
      :style="{ aspectRatio: `${size.width} / ${size.height}` }"
    >
      <!-- list-order: the catalog's order; one shows at a time. -->
      <img
        v-for="feature in shown"
        :key="feature.key"
        :src="sourceOf(feature)"
        :alt="t('site.features.pictureOf', {
          feature: t(`site.features.groups.${group.key}.features.${feature.key}.name`),
        })"
        :aria-hidden="feature.key !== showing"
        :data-feature-picture="feature.key"
        :data-picture-place="placeOf(feature)"
        :style="{ width: shareOf(feature) }"
        draggable="false"
        class="picture absolute h-auto select-none"
        :class="{ 'is-on': feature.key === showing }"
        @load="markLoaded(feature.key)"
        @error="markLoaded(feature.key)"
      >
      <iframe
        v-if="started"
        ref="frame"
        :src="frameAddress(started)"
        :title="t('site.features.pageOf', {
          feature: t(`site.features.groups.${group.key}.features.${picked.key}.name`),
        })"
        :inert="!onPage"
        data-feature-page
        class="page absolute left-0 top-0 origin-top-left border-0"
        :class="{ 'is-on': onPage }"
        :style="{
          width: `${size.width}px`,
          height: `${size.height}px`,
          transform: `scale(${width / size.width})`,
        }"
      />
      <!-- A feature whose page has no picture yet shows the part's overlay, large. -->
      <div
        v-if="!has(picked)"
        class="absolute inset-0 grid place-items-center p-10"
        aria-hidden="true"
        data-feature-stand-in
      >
        <div class="w-full max-w-md">
          <LiveWidget :name="group.widget" :scene="group.scene" fill />
        </div>
      </div>
    </div>
    <div
      v-if="has(picked)"
      class="brand-bob absolute -bottom-8 hidden w-[42%] lg:block"
      :class="flip ? '-left-8' : '-right-8'"
      aria-hidden="true"
    >
      <LiveWidget :name="group.widget" :scene="group.scene" fill />
    </div>
  </div>
</template>

<style scoped>
/* The frame has the page color of the pictures (#111111), so a short page reads as the full page it is. */
.frame {
  background: #111111;
  box-shadow: 0 30px 80px rgba(0, 0, 0, 0.45);
}
.picture,
.page {
  opacity: 0;
  transition: opacity 350ms ease;
}
/* A picked picture moves in from below and settles; the one it replaces fades where it lies. */
.picture {
  top: 0;
  left: 0;
  translate: 0 1.25rem;
  transition: opacity 350ms ease, translate 0s 350ms;
}
.picture[data-picture-place='dialog'] {
  top: 50%;
  left: 50%;
  translate: -50% calc(-50% + 1.25rem);
}
.picture.is-on,
.page.is-on {
  opacity: 1;
}
.picture.is-on {
  translate: 0 0;
  transition: opacity 350ms ease, translate 550ms var(--brand-ease);
}
.picture.is-on[data-picture-place='dialog'] {
  translate: -50% -50%;
}
@media (prefers-reduced-motion: reduce) {
  .picture,
  .picture.is-on,
  .page {
    transition: none;
  }
}
.glow {
  background:
    radial-gradient(ellipse at 30% 40%, color-mix(in srgb, var(--brand-violet) 55%, transparent), transparent 65%),
    radial-gradient(ellipse at 75% 70%, color-mix(in srgb, var(--brand-lime) 22%, transparent), transparent 60%);
}
</style>
