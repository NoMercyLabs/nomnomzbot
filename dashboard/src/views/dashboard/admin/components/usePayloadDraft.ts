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

import { computed, ref, watch } from 'vue';

import type { CompileFeedback } from '@/composables/useEditorBridge';
import { provideUnsavedGuard } from '@/composables/useUnsavedGuard';

// Keeps a payload; the answer says whether it was kept, and in words what happened.
export type KeepPayload = (payloadJson: string) => Promise<CompileFeedback>;

type PayloadDraftOptions = {
  // The payload the form holds now.
  json: () => string;
  keep: KeepPayload;
  // True while the form cannot be sent. The form itself says why.
  blocked?: () => boolean;
};

export type PayloadDraft = ReturnType<typeof usePayloadDraft>;

// The draft of one platform definition form. Only a payload that was kept counts as saved, so leaving after a
// refused save still asks. AdminPayloadDialog draws the frame and the ask. Call it after the refs `json` reads.
export function usePayloadDraft({ json, keep, blocked = () => false }: PayloadDraftOptions) {
  const current = computed<string>(json);
  const savedJson = ref<string>(current.value);
  const feedback = ref<CompileFeedback>();
  const saving = ref<boolean>(false);
  const guard = provideUnsavedGuard();
  let running: Promise<CompileFeedback> | null = null;

  const isDirty = (): boolean => current.value !== savedJson.value;

  // An answer speaks about the payload it saw, so the next edit drops it. At once (sync): an edit made just
  // before a save must not drop the answer to that save.
  watch(current, () => {
    feedback.value = undefined;
  }, { flush: 'sync' });

  async function send(sent: string): Promise<CompileFeedback> {
    saving.value = true;

    try {
      const answer = await keep(sent);

      if (answer.ok) {
        savedJson.value = sent;
      }

      feedback.value = answer;

      return answer;
    } finally {
      saving.value = false;
      running = null;
    }
  }

  // A second call during a save waits for the first.
  function save(): Promise<CompileFeedback> {
    running ??= send(current.value);

    return running;
  }

  guard.register({
    dirty: isDirty,
    save: async () => !blocked() && (await save()).ok && !isDirty(),
    // The form closes right after, so there is no saved copy to put back.
    discard: () => {
      savedJson.value = current.value;
    },
  });

  return {
    current,
    savedJson,
    feedback,
    saving,
    blocked: computed<boolean>(blocked),
    guard,
    save,
  } as const;
}
