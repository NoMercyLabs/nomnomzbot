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

import type * as monaco from 'monaco-editor/editor/editor.api.js';
import { onScopeDispose, ref, watch, type Ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { startStrictRules, type StrictRules } from './monaco/strict-rules';

type CodeFiles = {
  models: () => readonly monaco.editor.ITextModel[];
  revision: () => number;
};

/** The strict rules over the project's files while the viewer's "Strict rules" setting is on. */
export function useStrictRules(files: CodeFiles, enabled: Readonly<Ref<boolean>>) {
  const { t } = useI18n();
  const fixable = ref<number>(0);
  let rules: StrictRules | undefined;

  function stop(): void {
    rules?.dispose();
    rules = undefined;
    fixable.value = 0;
  }

  watch(enabled, (on) => {
    stop();

    if (!on) return;

    rules = startStrictRules(files.models, {
      fixOne: (rule) => t('codeEditor.strictRules.fixOne', { rule }),
      fixFile: () => t('codeEditor.strictRules.fixFile'),
    }, (count) => {
      fixable.value = count;
    });
  }, { immediate: true });

  watch(files.revision, () =>
    rules?.schedule());

  onScopeDispose(stop);

  return { fixable, fixAll: () => rules?.fixAll() } as const;
}
