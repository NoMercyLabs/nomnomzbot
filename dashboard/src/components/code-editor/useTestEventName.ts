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

import type { TestTrigger } from '@/composables/useEditorBridge';

// A test event by its plain name. One the texts do not know yet (a custom feed, a new OBS event) keeps the name the
// bot sent.
export function useTestEventName(): (trigger: TestTrigger) => string {
  const { t, te } = useI18n();

  return (trigger: TestTrigger): string => {
    const key = `codeEditor.testRun.events.${trigger.id.replaceAll('.', '_')}`;

    return te(key)
      ? t(key)
      : trigger.label;
  };
}
