<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One kept recap drawn by the real raid_recap widget (the same file the overlay serves), not a copy. The widget
// talks to the overlay host's global `NomNomz`; this page is that host for one recap. The widget draws on a fixed
// frame of the stream's output size, and the frame is scaled down to fit the dialog; the export reads the unscaled frame.
// The widget gets the channel's own recap overlay settings (layout, toggles, labels, colors) and the overlay theme
// goes on the frame; `fit` makes the credits layout one still that holds every section.
import { useElementSize } from '@vueuse/core';
import { computed, onMounted, onUnmounted, ref } from 'vue';

import type { StreamRecap } from '@/api/streamRecaps';
import type { WidgetSettings } from '@/api/widgets';
import { widgetSettingsHost } from '@/lib/widgetSettingsHost';

import RaidRecap from '../../../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/raid_recap.vue';
import { recapLook, type RecapSize } from './recapExport';

const props = defineProps<{
  recap: StreamRecap;
  size: RecapSize;
  settings: WidgetSettings;
}>();

type Handler = (data: { stream: { id: string } }) => void;

// The part of the overlay host's `NomNomz` this widget uses.
type Host = ReturnType<typeof widgetSettingsHost> & {
  on: (type: string, callback: Handler) => void;
  off: (type: string) => void;
  data: { streamStats: () => Promise<StreamRecap['stats']> };
  image: (url: string) => string;
};

const handlers: Record<string, Handler> = {};
const scope = globalThis as { NomNomz?: Host };
const previous = scope.NomNomz;
// The widget hides itself after its hold; a saved recap stays up for as long as the page is open.
const HOLD_SECONDS = 86_400;

// The theme stylesheet the overlay serves; the widget uses only its --nnz-* tokens and .nnz-* parts.
const THEME_LINK = 'data-recap-theme';

function linkTheme(): void {
  if (document.head.querySelector(`link[${THEME_LINK}]`)) return;

  const link = document.createElement('link');

  link.rel = 'stylesheet';
  link.href = '/overlay/theme.css';
  link.setAttribute(THEME_LINK, '');
  document.head.append(link);
}

linkTheme();

const look = computed(() => recapLook(props.settings));
const lookStyle = computed(() =>
  look.value.accent
    ? { '--nnz-accent': look.value.accent }
    : {});

// A preview and its PNG are a still: the credits layout is scaled to hold every section instead of rolling.
const host = {
  ...widgetSettingsHost({
    ...props.settings,
    holdSeconds: HOLD_SECONDS,
    roll: false,
    fit: true,
  }),
  on: (type, callback) => {
    handlers[type] = callback;
  },
  off: (type) => {
    delete handlers[type];
  },
  data: { streamStats: async () => props.recap.stats },
  // The overlay's image optimizer needs an overlay token; the signed-in page loads each image as it is.
  image: (url) => url,
} as const satisfies Host;

scope.NomNomz = host;

const frame = ref<HTMLElement | null>(null);
const box = ref<HTMLElement | null>(null);
const { width: boxWidth } = useElementSize(box);
const scale = computed(() =>
  boxWidth.value > 0
    ? boxWidth.value / props.size.width
    : 1);

onMounted(() => handlers['raid_recap.show']?.({ stream: { id: props.recap.streamId } }));

// After the widget is gone, because it still uses the host to stop. A newer preview keeps its own host.
onUnmounted(() => {
  if (scope.NomNomz === host) {
    scope.NomNomz = previous;
  }
});

defineExpose({ frame });
</script>

<template>
  <div ref="box" class="w-full overflow-hidden rounded-md" :style="{ aspectRatio: `${size.width} / ${size.height}` }">
    <div
      ref="frame"
      data-recap-frame
      class="relative origin-top-left overflow-hidden bg-black"
      :data-nnz-theme="look.theme"
      :style="{ ...lookStyle, width: `${size.width}px`, height: `${size.height}px`, transform: `scale(${scale})`, contain: 'layout paint' }"
    >
      <RaidRecap />
    </div>
  </div>
</template>
