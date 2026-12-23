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

// Why a preview shows no widget at all, for a page outside the code editor. A run error leaves the widget on
// screen (a sample that asks the bot for speech, which the preview has not); the code editor shows that one.
import { computed, type ComputedRef } from 'vue';
import { useI18n } from 'vue-i18n';

import type { WidgetPreview } from './useWidgetPreview';

export function usePreviewFailure(preview: WidgetPreview): ComputedRef<string | null> {
  const { t } = useI18n();

  return computed(() => {
    const note = preview.note.value;

    if (note?.error)
      return [t(`codeEditor.labels.${note.key}`, note.values), note.detail].filter(Boolean).join(' ');

    const error = preview.error.value;

    return error?.kind === 'build'
      ? error.message
      : null;
  });
}
