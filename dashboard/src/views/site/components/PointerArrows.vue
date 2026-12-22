<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Drawn arrows over a stage: each runs from a message box to the thing it talks about, wherever the layout put the
// two (Stoney, 2026-12-22). The stage is this part's parent, which must be positioned; the arrows are measured again
// whenever it changes size.
import { useEventListener, useResizeObserver } from '@vueuse/core';
import { computed, onMounted, ref, useTemplateRef, watch } from 'vue';

import { type Box, type PointerLink, type PointerShape, pointerPath } from './pointerPath';

const props = defineProps<{ links: PointerLink[] }>();

const layer = useTemplateRef<SVGSVGElement>('layer');
const stage = computed(() => layer.value?.parentElement);
const shapes = ref<PointerShape[]>([]);

function boxOf(element: Element, frame: DOMRect) {
  const rect = element.getBoundingClientRect();

  return {
    x: rect.x - frame.x,
    y: rect.y - frame.y,
    width: rect.width,
    height: rect.height,
  } as const satisfies Box;
}

function measure() {
  const frame = stage.value?.getBoundingClientRect();

  if (!frame) {
    return;
  }

  shapes.value = props.links.flatMap((link) => {
    const from = stage.value?.querySelector(link.from);
    const to = stage.value?.querySelector(link.to);
    const shape = from && to
      ? pointerPath(boxOf(from, frame), boxOf(to, frame), link.bend, link.anchor)
      : undefined;

    return shape
      ? [shape]
      : [];
  });
}

onMounted(measure);
// New links are measured once the page has drawn what they point at.
watch(() => props.links, measure, { flush: 'post' });
useResizeObserver(stage, measure);
useEventListener('resize', measure);
// A picture that loads late moves what the arrows point at.
useEventListener(stage, 'load', measure, { capture: true });
</script>

<template>
  <svg
    ref="layer"
    aria-hidden="true"
    data-pointer-arrows
    class="pointer-events-none absolute inset-0 z-10 size-full overflow-visible"
  >
    <!-- list-order: the arrows follow their links, which the screen that draws them orders -->
    <g v-for="shape in shapes"
       :key="shape.line"
       fill="none"
       stroke-linecap="round"
       stroke-linejoin="round"
    >
      <path :d="shape.line" class="edge" />
      <path :d="shape.head" class="edge" />
      <path :d="shape.line" class="ink" />
      <path :d="shape.head" class="ink" />
    </g>
  </svg>
</template>

<style scoped>
/* A paper line with a dark edge, as a marker drawn over the page: it reads on the picture and on the background. */
.edge {
  stroke: var(--brand-outline);
  stroke-width: 9px;
}
.ink {
  stroke: var(--brand-paper);
  stroke-width: 4px;
}
</style>
