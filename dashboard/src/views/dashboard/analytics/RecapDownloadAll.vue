<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Every kept recap as a picture, in one zip file. The overlay draws a picture only while it is on the page, so the
// recaps are drawn here one after the other, in view: a browser slows down a frame that is out of sight.
import { until } from '@vueuse/core';
import { zipSync, type Zippable } from 'fflate';
import { computed, nextTick, onBeforeUnmount, onMounted, ref, shallowRef, useTemplateRef } from 'vue';
import { useI18n } from 'vue-i18n';

import type { StreamRecap } from '@/api/streamRecaps';
import type { Widget } from '@/api/widgets';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import {
  DialogBody,
  DialogClose,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Progress } from '@/components/ui/progress';
import { downloadFile } from '@/lib/download';

import { pngBytes, recapFileNames, recapResolution } from './recapExport';
import RecapPreview from './RecapPreview.vue';

const props = defineProps<{
  channelId: string;
  widget: Widget;
  recaps: StreamRecap[];
}>();

const emit = defineEmits<{ done: [] }>();

const READY_TIMEOUT_MS = 30_000;

const { t } = useI18n();
const page = 'dashboard.analytics.recaps.all';
// A recap kept while the pictures are made waits for the next download.
const recaps = [...props.recaps];
const names = recapFileNames(recaps);
const preview = useTemplateRef<InstanceType<typeof RecapPreview>>('preview');
const at = ref(0);
const missed = ref(0);
const finished = ref(false);
const shown = shallowRef<StreamRecap>(recaps[0]!);
const size = computed(() => recapResolution(shown.value));

let stopped = false;

async function picture(recap: StreamRecap): Promise<string> {
  shown.value = recap;
  await nextTick();

  await until(() => Boolean(preview.value?.ready || preview.value?.failure)).toBe(true, {
    timeout: READY_TIMEOUT_MS,
    throwOnTimeout: true,
  });

  // A preview that failed has no frame to draw, so this throws and the recap counts as missed.
  return preview.value!.capture();
}

async function run(): Promise<void> {
  const files: Zippable = {};

  for (const [index, recap] of recaps.entries()) {
    at.value = index;

    try {
      files[names[index]!] = pngBytes(await picture(recap));
    } catch {
      missed.value += 1;
    }

    if (stopped) return;
  }

  at.value = recaps.length;
  finished.value = true;

  if (missed.value < recaps.length) {
    // A PNG is already compressed, so the zip only packs.
    downloadFile('recaps.zip', zipSync(files, { level: 0 }), 'application/zip');
  }

  if (missed.value === 0) {
    emit('done');
  }
}

onMounted(run);

onBeforeUnmount(() => {
  stopped = true;
});
</script>

<template>
  <DialogHeader>
    <DialogTitle>{{ t(`${page}.title`) }}</DialogTitle>
    <DialogDescription class="tabular-nums" data-recap-progress>
      {{ finished
        ? t(`${page}.finished`)
        : t(`${page}.progress`, { current: at + 1, total: recaps.length }) }}
    </DialogDescription>
  </DialogHeader>
  <Progress class="flex-none" :model-value="at / recaps.length * 100" :label="t(`${page}.title`)" />
  <DialogBody v-if="!finished">
    <RecapPreview
      ref="preview"
      :key="shown.streamId"
      :channel-id="channelId"
      :widget="widget"
      :recap="shown"
      :size="size"
    />
  </DialogBody>
  <InlineNotice v-if="finished && missed" tone="error" compact data-recap-missed>
    {{ missed === recaps.length
      ? t(`${page}.failed`)
      : t(`${page}.missed`, { count: missed, total: recaps.length }) }}
  </InlineNotice>
  <DialogFooter>
    <DialogClose as-child>
      <Button variant="outline">
        {{ finished
          ? t('dashboard.analytics.recaps.close')
          : t(`${page}.cancel`) }}
      </Button>
    </DialogClose>
  </DialogFooter>
</template>
