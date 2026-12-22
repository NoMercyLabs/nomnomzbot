<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One of the bot's real widgets on the homepage, running live as on stream: the real widget code on made-up events
// (widget-demo.html, src/widget-demo/scenes.ts), in a 1080p overlay frame. The frame reports the area the widget
// draws in; that area is shown, scaled to the box. Until the live widget has settled, its own picture in the same area
// stands in (posterOf), so the swap shows no change. With reduced motion the widget's still picture shows instead
// (scripts/capture-widgets.mjs). It fades in once its picture is loaded.
// Stoney, 2026-12-09: "make everything realistic and animated as they would on a stream".
import { useEventListener, useIntersectionObserver, usePreferredReducedMotion } from '@vueuse/core';
import { computed, ref, useTemplateRef } from 'vue';

import { useBoxSize } from '@/composables/useLayout';

import type { Area } from './widgetArea';
import { FRAME, posterOf, savedArea, widgetWidth } from './widgetArea';

// `zoom` is the widget's size against the screen it sits on, where 1 is its true size on a 1920 wide stream. Every
// widget on a screen shares it, so their text and parts match in size, as on one stream.
// `fill` makes it take its parent's whole width instead, for a parent sized by `widgetWidth`.
const props = withDefaults(defineProps<{
  name: string;
  scene?: string;
  zoom?: number;
  fill?: boolean;
}>(), { zoom: 1.3 });

const saved = savedArea(props.name, props.scene);
const ownWidth = props.fill
  ? undefined
  : widgetWidth(props.name, props.scene, props.zoom);

const box = useTemplateRef<HTMLElement>('box');
const frame = useTemplateRef<HTMLIFrameElement>('frame');
const seen = ref(false);
// The live widget has drawn and its entrance is over, so it looks like its picture now.
const drawn = ref(false);
// The picture has loaded, or cannot load: nothing is left to wait for.
const pictured = ref(false);
const reported = ref<Area | null>(null);
const area = computed(() => saved ?? reported.value);
const reduced = usePreferredReducedMotion();
const live = computed(() => reduced.value !== 'reduce');
const { width } = useBoxSize(box);
const scale = computed(() =>
  area.value
    ? width.value / area.value.width
    : 0);
// A picture name is the widget key with its look after a dash (`chat_box-print`); no dash is the sticker look.
const address = computed(() => {
  const [widget, look = 'sticker'] = props.name.split('-');

  return `/widget-demo.html?widget=${widget}&scene=${props.scene ?? widget}&look=${look}`;
});

useEventListener(window, 'message', (event: MessageEvent<{ __nnzDemoArea?: Area; settled?: boolean }>) => {
  if (event.source !== frame.value?.contentWindow || !event.data?.__nnzDemoArea) return;

  reported.value = event.data.__nnzDemoArea;
  drawn.value ||= event.data.settled === true;
});

// The picture loads as soon as the widget is near the screen (seen) and stands in until the live widget has drawn, so
// the reader never meets an empty spot that fills in late (aaoa, 2026-12-10: "some animations load slow").
const poster = computed(() => seen.value && !!area.value && !drawn.value);
const shown = computed(() => seen.value && (pictured.value || drawn.value));

const { stop } = useIntersectionObserver(box, ([entry]) => {
  if (!entry?.isIntersecting) {
    return;
  }

  seen.value = true;
  stop();
  // Any edge in view, or just above or below it: a widget hanging off a page's edge starts with the page, not only once the
  // reader scrolls further (Stoney, 2026-12-09: "still not triggered because of scroll position").
  // A full screen ahead, so the frame has loaded before the reader reaches it (aaoa, 2026-12-10: "some animations load slow").
}, { threshold: 0, rootMargin: '100% 0px 100% 0px' });
</script>

<template>
  <div
    ref="box"
    aria-hidden="true"
    class="brand-tilt"
    :class="{ 'brand-appear': shown }"
    :style="{ opacity: shown ? undefined : 0, width: ownWidth }"
  >
    <!-- The box takes the widget's measured size before it starts, so the start trigger watches where it paints. -->
    <div
      v-if="live"
      class="relative"
      :class="{ 'h-0 overflow-hidden': !area }"
      :style="area ? { aspectRatio: `${area.width} / ${area.height}` } : undefined"
    >
      <img v-if="poster"
           class="absolute inset-0 size-full"
           :src="posterOf(name, scene)"
           alt=""
           @load="pictured = true"
           @error="pictured = true"
      >
      <iframe
        v-if="seen"
        ref="frame"
        :src="address"
        title=""
        tabindex="-1"
        class="pointer-events-none absolute left-0 top-0 origin-top-left border-0 bg-transparent"
        :class="{ 'opacity-0': !drawn }"
        :style="{
          width: `${FRAME.width}px`,
          height: `${FRAME.height}px`,
          colorScheme: 'light',
          transform: area ? `scale(${scale}) translate(${-area.x}px, ${-area.y}px)` : undefined,
        }"
      />
    </div>
    <img v-if="!live || !area"
         class="block h-auto w-full"
         :src="`/brand/widgets/${name}.webp`"
         alt=""
         loading="lazy"
         @load="pictured = true"
         @error="pictured = true"
    >
  </div>
</template>
