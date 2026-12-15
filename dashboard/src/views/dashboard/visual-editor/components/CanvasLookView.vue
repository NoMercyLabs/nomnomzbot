<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What one canvas item draws. A capture never reaches the dashboard, so a game, screen or camera plays a looping test
// video with the item's crop, mask and blur on it, and a window draws as its app. A browser source is a named box,
// never a live page.
import { computed } from 'vue';

import AppPoster from './AppPoster.vue';
import type { CaptureSample } from './captureLook';
import type { CanvasItem, Placement } from './useSceneLayers';
import WidgetFrame from './WidgetFrame.vue';

const props = defineProps<{
  item: CanvasItem;
  placement: Placement;
  // A named box draws its label only when no other label shares its spot (see boxLabels).
  labeled: boolean;
}>();

const SAMPLES = {
  game: 'game.webm',
  camera: 'camera.webm',
} as const satisfies Record<CaptureSample, string>;

function sampleUrl(sample: CaptureSample): string {
  return `${import.meta.env.BASE_URL}visual-editor-samples/${SAMPLES[sample]}`;
}

// A rounded mask uses a corner of a tenth of the short side, as a mask image in OBS would look.
const maskStyle = computed(() => {
  const { mask, width, height } = props.placement;

  // A true circle in the middle of the box, whatever its shape, as a camera circle mask.
  if (mask === 'circle')
    return { clipPath: 'circle(closest-side)' } as const satisfies Record<string, string>;

  return mask === 'rounded'
    ? { borderRadius: `${Math.round(Math.min(width, height) / 10)}px` } as const satisfies Record<string, string>
    : {} as const satisfies Record<string, string>;
});

const videoStyle = computed(() => {
  const { crop, blur } = props.placement;

  return {
    clipPath: `inset(${crop.top}px ${crop.right}px ${crop.bottom}px ${crop.left}px)`,
    filter: blur > 0
      ? `blur(${blur}px)`
      : 'none',
  } as const satisfies Record<string, string>;
});
</script>

<template>
  <WidgetFrame v-if="item.look.type === 'widget'" :widget="item.look.widget" />
  <div
    v-else-if="item.look.type === 'video'"
    class="size-full overflow-hidden"
    :style="maskStyle"
    data-ve-capture
  >
    <video
      class="pointer-events-none block size-full object-cover"
      :style="videoStyle"
      :src="sampleUrl(item.look.sample)"
      autoplay
      muted
      loop
      playsinline
      :data-ve-sample="item.look.sample"
    />
  </div>
  <div
    v-else-if="item.look.type === 'app'"
    class="size-full overflow-hidden"
    :style="maskStyle"
    data-ve-capture
  >
    <AppPoster :name="item.name" :app="item.look.app" />
  </div>
  <div
    v-else-if="item.look.type === 'color'"
    class="size-full"
    :style="{ backgroundColor: item.look.color }"
    data-ve-color
  />
  <div
    v-else
    class="flex size-full flex-col items-center justify-center gap-2 border border-dashed p-4 text-center"
    data-ve-poster
  >
    <template v-if="labeled">
      <span class="max-w-full truncate text-3xl font-medium text-foreground">{{ item.name }}</span>
      <span class="text-2xl whitespace-nowrap text-muted-foreground">
        {{ $t(`dashboard.visualEditor.poster.${item.look.kind}`) }}
      </span>
    </template>
  </div>
</template>
