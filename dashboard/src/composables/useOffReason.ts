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

import { useI18n } from 'vue-i18n';

export type SaveState = {
  // The person's role may change this; true when the page shows Save only to a person who may.
  writable?: boolean;
  dirty: boolean;
  invalid?: boolean;
};

// Why a Save with more than one condition is off, for the disabledReason of its Button.
// Undefined means the button is on. The first reason that blocks the person wins.
export function useOffReason() {
  const { t } = useI18n();

  function saveOff({ writable = true, dirty, invalid = false }: SaveState): string | undefined {
    if (!writable)
      return t('common.readOnly');

    if (!dirty)
      return t('common.off.noChanges');

    return invalid
      ? t('common.off.fixFields')
      : undefined;
  }

  return { saveOff };
}
