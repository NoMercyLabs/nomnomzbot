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

import { computed, nextTick, ref, watch, type Ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { keysOf } from '@/lib/array';
import { errorText, fieldErrorLines } from '@/lib/errors';

import { providePendingSaves } from './usePendingSaves';

type EditorFormOptions<Form> = {
  // The form of the saved row. Read again after each save, so a saved form counts as clean.
  saved: () => Form;
  // What is wrong with the form in words, or nothing when it can be sent.
  problem?: (form: Form) => string | undefined;
  send: (form: Form) => Promise<void>;
  // The page's own words for a refusal it knows; every other refusal reads as the server's answer.
  reason?: (error: Error) => string | undefined;
  // Fields the server takes but never sends back, like a secret. They empty again after a save.
  writeOnly?: readonly (keyof Form)[];
};

// The draft of an open row in a list-and-detail page: the form, how many fields differ from the saved row, and
// what Save and Discard do. A refused save keeps the draft and says why.
export function useEditorForm<Form extends object>({
  saved,
  problem,
  send,
  reason,
  writeOnly = [],
}: EditorFormOptions<Form>) {
  const { t } = useI18n();
  const form = ref(saved()) as Ref<Form>;
  const failure = ref<string | undefined>(undefined);

  // The steps of a picked pipeline save and discard with this form.
  const parts = providePendingSaves();

  const ownCount = computed<number>(() => {
    const before = saved();

    return keysOf(before).filter((field) =>
      JSON.stringify(form.value[field]) !== JSON.stringify(before[field])).length;
  });
  const dirtyCount = computed<number>(() => ownCount.value + Number(parts.dirty.value));

  // The server may store a sent value a little differently (trimmed, raised to a limit), and another person may
  // change the row. A form that is clean, or that holds what was just sent, takes the new row over; a form someone
  // is still typing in stays.
  let sentForm: string | undefined = undefined;

  // A list may show a save before the server answers and put the old row back on a refusal, so the row says
  // nothing about the form until the answer is in.
  let sending = false;

  watch(() => JSON.stringify(saved()), (_after, before) => {
    if (sending) return;

    const shown = JSON.stringify(form.value);

    if (shown === before || shown === sentForm) {
      form.value = saved();
    }
  });

  // A refusal speaks about the form it saw, so the next edit drops it. At once (sync): an edit made just before a
  // save must not drop the answer to that save.
  watch(form, () => {
    failure.value = undefined;
  }, { deep: true, flush: 'sync' });

  // Also used for a change that saves at once, like a switch, so its refusal shows in the same place.
  async function attempt(run: () => Promise<void>): Promise<void> {
    failure.value = undefined;

    try {
      await run();
    } catch (error) {
      const known = error instanceof Error
        ? reason?.(error)
        : undefined;

      failure.value = known ?? [errorText(error, t), ...fieldErrorLines(error)].join(' ');
    }
  }

  async function submit(): Promise<void> {
    const wrong = problem?.(form.value);

    if (wrong !== undefined) {
      failure.value = wrong;

      return;
    }

    failure.value = undefined;

    // A part that fails to save says so itself.
    if (!(await parts.saveAll()) || ownCount.value === 0) return;

    const rowBefore = JSON.stringify(saved());

    sentForm = JSON.stringify(form.value);
    sending = true;
    await attempt(() => send(form.value));
    await nextTick();
    sending = false;

    // A refused form was not taken over, so a later change of the row must not replace it.
    if (failure.value !== undefined) {
      sentForm = undefined;

      return;
    }

    // Someone who typed on during the save keeps what they typed.
    if (JSON.stringify(form.value) !== sentForm) return;

    if (JSON.stringify(saved()) !== rowBefore) {
      form.value = saved();
    } else {
      // The list reads the saved row a moment later; the watch above takes it over then.
      emptyWriteOnly();
    }

    sentForm = JSON.stringify(form.value);
  }

  // Save for the ask before leaving (useUnsavedGuard): true when nothing was refused, so leaving is safe.
  async function saveToLeave(): Promise<boolean> {
    await submit();

    return failure.value === undefined && !parts.dirty.value;
  }

  function emptyWriteOnly(): void {
    const before = saved();

    for (const field of writeOnly) {
      form.value[field] = before[field];
    }
  }

  function discard(): void {
    failure.value = undefined;
    form.value = saved();
    parts.discardAll();
  }

  return {
    form,
    failure,
    dirtyCount,
    attempt,
    submit,
    saveToLeave,
    discard,
  };
}
