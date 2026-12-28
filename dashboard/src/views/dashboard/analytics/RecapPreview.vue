<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The still picture of one kept recap, scaled to the width of the dialog. An overlay is drawn for a 1080 pixel high
// page, so the recap gets a page of that size in the shape of the stream; the saved picture enlarges it to the real
// size, and a 1440p stream does not end up with small text.
import { useQuery } from '@tanstack/vue-query';
import { useElementSize } from '@vueuse/core';
import { computed, useTemplateRef } from 'vue';
import { useI18n } from 'vue-i18n';

import type { StreamRecap } from '@/api/streamRecaps';
import { widgetProjectOptions, type Widget } from '@/api/widgets';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Spinner } from '@/components/ui/spinner';

import RecapFrame from './RecapFrame.vue';
import { recapPage, type RecapSize } from './recapExport';

const props = defineProps<{
  channelId: string;
  widget: Widget;
  recap: StreamRecap;
  size: RecapSize;
}>();

const { t } = useI18n();
const project = useQuery(computed(() => widgetProjectOptions(props.channelId, props.widget.id)));
const drawn = useTemplateRef<InstanceType<typeof RecapFrame>>('drawn');
const box = useTemplateRef<HTMLElement>('box');
const { width: boxWidth } = useElementSize(box);

const page = computed<RecapSize>(() => recapPage(props.size));
const pageStyle = computed(() => ({
  width: `${page.value.width}px`,
  height: `${page.value.height}px`,
  transform: `scale(${boxWidth.value / page.value.width})`,
}));
const ready = computed<boolean>(() => drawn.value?.ready ?? false);
const failure = computed<string | null>(() =>
  project.error.value?.message ?? drawn.value?.failure ?? null);

async function capture(): Promise<string> {
  if (!drawn.value)
    throw new Error('The recap is not on the page.');

  return drawn.value.capture(props.size);
}

defineExpose({
  ready,
  failure,
  capture,
});
</script>

<template>
  <InlineNotice v-if="failure" tone="error" :title="t('dashboard.analytics.recaps.previewFailed')">
    {{ failure }}
  </InlineNotice>
  <div
    v-show="!failure"
    ref="box"
    class="relative w-full overflow-hidden rounded-md bg-black"
    :style="{ aspectRatio: `${size.width} / ${size.height}` }"
  >
    <RecapFrame
      v-if="project.data.value"
      ref="drawn"
      class="origin-top-left"
      :style="pageStyle"
      :channel-id="channelId"
      :widget="widget"
      :project="project.data.value"
      :recap="recap"
    />
    <div v-if="!ready" data-recap-loading class="absolute inset-0 grid place-items-center bg-black text-white">
      <Spinner class="size-6" :label="$t('common.loading')" />
    </div>
  </div>
</template>
