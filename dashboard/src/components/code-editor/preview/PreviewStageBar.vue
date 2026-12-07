<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// How the preview shows the widget: the size it is drawn at, the picture behind it, and fit or actual size.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import Add from '~icons/nnz/add';
import Subtract from '~icons/nnz/subtract';
import OptionSelect, { type Choice } from '@/components/layout/OptionSelect.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import type { WidgetSize } from '@/composables/useEditorBridge';
import { BACKDROPS, STAGE_SIZES, type Backdrop, type StageSize } from './usePreviewStage';

defineProps<{ scale: number; fits: boolean }>();

const emit = defineEmits<{
  zoomIn: [];
  zoomOut: [];
  toggleFit: [];
}>();

const size = defineModel<StageSize>('size', { required: true });
const custom = defineModel<WidgetSize>('custom', { required: true });
const backdrop = defineModel<Backdrop>('backdrop', { required: true });
const SMALLEST = 16;
const LARGEST = 7680;

const { t } = useI18n();

const sizes = computed<Choice[]>(() =>
  STAGE_SIZES.map((value) => ({ value, label: t(`codeEditor.stage.sizes.${value}`) })));

const backdrops = computed<Choice[]>(() =>
  BACKDROPS.map((value) => ({ value, label: t(`codeEditor.stage.backdrops.${value}`) })));

// A half-typed number is not a size yet, so the widget keeps the last good one.
function resize(side: keyof WidgetSize, typed: string | number): void {
  const pixels = Math.round(Number(typed));

  if (pixels >= SMALLEST && pixels <= LARGEST) {
    custom.value = { ...custom.value, [side]: pixels };
  }
}
</script>

<template>
  <div class="flex shrink-0 flex-col gap-2" data-stage-bar>
    <div class="flex items-center gap-2">
      <div class="min-w-0 flex-1">
        <OptionSelect
          v-model="size"
          :options="sizes"
          :aria-label="$t('codeEditor.stage.size')"
          data-stage-size
        />
      </div>
      <div class="min-w-0 flex-1">
        <OptionSelect
          v-model="backdrop"
          :options="backdrops"
          :aria-label="$t('codeEditor.stage.backdrop')"
          data-stage-backdrop
        />
      </div>
      <div class="flex shrink-0 items-center">
        <Button
          variant="ghost"
          size="icon"
          :title="$t('codeEditor.stage.zoomOut')"
          :aria-label="$t('codeEditor.stage.zoomOut')"
          data-stage-zoom-out
          @click="emit('zoomOut')"
        >
          <Subtract class="size-4" aria-hidden="true" />
        </Button>
        <Button
          variant="ghost"
          size="sm"
          class="w-14 tabular-nums"
          :aria-pressed="!fits"
          :title="fits ? $t('codeEditor.stage.actualSize') : $t('codeEditor.stage.fit')"
          :aria-label="fits ? $t('codeEditor.stage.actualSize') : $t('codeEditor.stage.fit')"
          data-stage-zoom
          @click="emit('toggleFit')"
        >
          {{ $t('codeEditor.stage.zoom', { percent: Math.round(scale * 100) }) }}
        </Button>
        <Button
          variant="ghost"
          size="icon"
          :title="$t('codeEditor.stage.zoomIn')"
          :aria-label="$t('codeEditor.stage.zoomIn')"
          data-stage-zoom-in
          @click="emit('zoomIn')"
        >
          <Add class="size-4" aria-hidden="true" />
        </Button>
      </div>
    </div>
    <div v-if="size === 'custom'" class="flex items-center gap-2">
      <Input
        type="number"
        :min="SMALLEST"
        :max="LARGEST"
        :default-value="custom.width"
        :aria-label="$t('codeEditor.stage.width')"
        data-stage-width
        @update:model-value="resize('width', $event)"
      />
      <Input
        type="number"
        :min="SMALLEST"
        :max="LARGEST"
        :default-value="custom.height"
        :aria-label="$t('codeEditor.stage.height')"
        data-stage-height
        @update:model-value="resize('height', $event)"
      />
    </div>
  </div>
</template>
