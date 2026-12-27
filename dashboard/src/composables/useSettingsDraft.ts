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

import { computed, ref, shallowRef, watch, type Ref } from 'vue';

import { keysOf } from '@/lib/array';
import { claimError } from '@/lib/errors';

import { useUnsavedGuard, type UnsavedSource } from './useUnsavedGuard';

type SettingsDraftOptions<Form extends object | null> = {
  // The form of the saved settings; null until they are loaded, for a page that has nothing to show before that.
  saved: () => Form;
  // False for a person who may only read: their form never counts as typed work.
  writable: () => boolean;
  // False while the form holds a value the bot would refuse.
  canSend?: (form: NonNullable<Form>) => boolean;
  send: (form: NonNullable<Form>) => Promise<void>;
  // Says why a save was refused. The draft stays.
  refused: (error: Error) => void;
};

// A form holds JSON data only, so this copy is complete; it also reads through Vue's proxies.
function copy<Value>(value: Value): Value {
  return JSON.parse(JSON.stringify(value)) as Value;
}

function sameField<Values extends object>(
  form: Values,
  before: Values,
  field: keyof Values,
): boolean {
  return JSON.stringify(form[field]) === JSON.stringify(before[field]);
}

function isChanged<Values extends object>(form: Values, before: Values): boolean {
  return keysOf(form).some((field) => !sameField(form, before, field));
}

// Gives every field the person did not change its new saved value. A field the bot now leaves out counts too:
// the API omits empty fields.
function followSaved<Values extends object>(form: Values, before: Values, fresh: Values): void {
  for (const field of keysOf({ ...before, ...fresh })) {
    if (sameField(form, before, field)) {
      form[field] = fresh[field];
    }
  }
}

// The draft of a settings page. Each field follows the saved settings until the person changes that field: a
// change made elsewhere never overwrites a typed field, and a save never writes an old value back over it.
// Inside a frame the draft makes leaving ask by itself. A page that draws the frame itself passes `unsaved` to
// SettingsPageFrame. A row of a list uses useEditorForm.
export function useSettingsDraft<Form extends object | null>({
  saved,
  writable,
  canSend = () => true,
  send,
  refused,
}: SettingsDraftOptions<Form>) {
  const start = saved();
  // What the bot holds, as far as this page knows. A field that differs from it is typed work.
  const base = shallowRef<Form>(copy(start));
  const draft = ref(copy(start)) as Ref<Form>;

  const dirty = computed<boolean>(() => {
    const form = draft.value;
    const before = base.value;

    if (form === null || before === null || !writable())
      return false;

    return isChanged(form, before);
  });

  function takeOver(next: Form): void {
    const form = draft.value;
    const before = base.value;
    const fresh = copy(next);

    base.value = copy(next);

    if (form === null || before === null || fresh === null) {
      draft.value = fresh;

      return;
    }

    followSaved(form, before, fresh);
  }

  let running: Promise<boolean> | null = null;

  // A read that lands during a save waits for the answer, so it cannot put the old value back in the form.
  watch(() => JSON.stringify(saved()), () => {
    if (running === null) {
      takeOver(saved());
    }
  });

  async function transmit(form: NonNullable<Form>): Promise<boolean> {
    const sent = copy(form);
    const before = JSON.stringify(saved());
    let isSaved = false;

    try {
      await send(sent);
      // What was sent counts as saved, also when the bot stores it a little differently (trimmed).
      base.value = sent;
      isSaved = true;
    } catch (error) {
      claimError(error);

      const failure = error instanceof Error
        ? error
        : new Error(String(error));

      refused(failure);
    }

    if (JSON.stringify(saved()) !== before) {
      takeOver(saved());
    }

    return isSaved;
  }

  // True when the form was saved. A second call during a save waits for the first.
  async function submit(): Promise<boolean> {
    if (running !== null)
      return running;

    const form = draft.value;

    if (form === null || !writable() || !canSend(form))
      return false;

    running = transmit(form);

    try {
      return await running;
    } finally {
      running = null;
    }
  }

  function discard(): void {
    draft.value = copy(base.value);
  }

  const unsaved = {
    dirty: () => dirty.value,
    save: async () => (await submit()) && !dirty.value,
    discard,
  } as const satisfies UnsavedSource;

  useUnsavedGuard(unsaved);

  return {
    draft,
    dirty,
    submit,
    discard,
    unsaved,
  };
}
