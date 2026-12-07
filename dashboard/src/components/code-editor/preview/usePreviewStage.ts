// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

// The stage the preview draws the widget on: the size of its OBS browser source, scaled down to fit the panel,
// so positions and text sizes match the stream. The zoom and the background are remembered; the size starts at
// the widget's own every time.
import { useStorage, type MaybeComputedElementRef } from '@vueuse/core';
import { computed, ref } from 'vue';
import type { WidgetSize } from '@/composables/useEditorBridge';
import { useBoxSize } from '@/composables/useLayout';

export const BACKDROPS = ['checker', 'dark', 'light', 'game'] as const;
export type Backdrop = (typeof BACKDROPS)[number];

const PRESETS = {
  fullHd: { width: 1920, height: 1080 },
  hd: { width: 1280, height: 720 },
  vertical: { width: 1080, height: 1920 },
} as const satisfies Record<string, WidgetSize>;

export const STAGE_SIZES = ['own', 'fullHd', 'hd', 'vertical', 'custom'] as const;
export type StageSize = (typeof STAGE_SIZES)[number];

export function usePreviewStage(panel: MaybeComputedElementRef, own: WidgetSize = PRESETS.fullHd) {
  const choice = ref<StageSize>('own');
  const custom = ref<WidgetSize>({ ...own });
  const backdrop = useStorage<Backdrop>('nnz.editor.preview.backdrop', 'checker');
  const actual = useStorage<boolean>('nnz.editor.preview.actualSize', false);
  const room = useBoxSize(panel);

  const size = computed<WidgetSize>(() => {
    if (choice.value === 'own')
      return own;

    return choice.value === 'custom'
      ? custom.value
      : PRESETS[choice.value];
  });

  const scale = computed<number>(() => {
    const { width, height } = size.value;

    return actual.value
      ? 1
      : Math.min(1, room.width.value / width, room.height.value / height);
  });

  const stageStyle = computed(() => ({
    width: `${size.value.width * scale.value}px`,
    height: `${size.value.height * scale.value}px`,
  }));

  const frameStyle = computed(() => ({
    width: `${size.value.width}px`,
    height: `${size.value.height}px`,
    transform: `scale(${scale.value})`,
  }));

  return {
    choice,
    custom,
    backdrop,
    actual,
    scale,
    stageStyle,
    frameStyle,
  } as const;
}

export type PreviewStage = ReturnType<typeof usePreviewStage>;
