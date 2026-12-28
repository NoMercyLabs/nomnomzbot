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

import { computed, type ComputedRef } from 'vue';
import { useI18n } from 'vue-i18n';

import type { PlatformDefaultPreviewState } from '@/composables/usePlatformDefaultPreview';

// Why the Apply button of a platform-default dialog is off. Undefined means it can be pressed.
export function useApplyOffReason(
  preview: PlatformDefaultPreviewState,
): ComputedRef<string | undefined> {
  const { t } = useI18n();

  function offKey(): string | undefined {
    if (preview.canApply.value)
      return undefined;

    if (preview.failed.value)
      return 'common.off.previewFirst';

    if (preview.pending.value)
      return 'common.off.waitForData';

    if (preview.preview.value === undefined)
      return 'common.off.changeFirst';

    return 'common.off.confirmWarning';
  }

  return computed<string | undefined>(() => {
    const key = offKey();

    return key === undefined
      ? undefined
      : t(key);
  });
}
