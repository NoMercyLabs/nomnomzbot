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

import { mount } from '@vue/test-utils';
import { describe, expect, it } from 'vitest';
import { defineComponent, nextTick, ref, type Ref } from 'vue';

import { useSettingsDraft } from '../useSettingsDraft';

type Form = { name: string; seconds: number };

function setup(row: Ref<Form>, send: (form: Form) => Promise<void>) {
  const held: { form?: ReturnType<typeof useSettingsDraft<Form>> } = {};

  mount(defineComponent({
    setup() {
      held.form = useSettingsDraft<Form>({
        saved: () => row.value,
        writable: () => true,
        send,
        refused: () => undefined,
      });

      return () => null;
    },
  }));

  return held.form!;
}

describe('useSettingsDraft', () => {
  it('keeps a typed field on a server change and sends the new value of the untouched field', async () => {
    const row = ref<Form>({ name: 'a', seconds: 30 });
    const sent: Form[] = [];
    const form = setup(row, async (body) => {
      sent.push(body);
    });

    form.draft.value.name = 'typed';
    row.value = { name: 'b', seconds: 60 };
    await nextTick();

    expect(form.draft.value).toEqual({ name: 'typed', seconds: 60 });

    await form.submit();

    expect(sent).toEqual([{ name: 'typed', seconds: 60 }]);
    expect(form.dirty.value).toBe(false);
  });

  it('stays clean when an untouched form follows a server change', async () => {
    const row = ref<Form>({ name: 'a', seconds: 30 });
    const form = setup(row, async () => undefined);

    row.value = { name: 'b', seconds: 60 };
    await nextTick();

    expect(form.draft.value).toEqual({ name: 'b', seconds: 60 });
    expect(form.dirty.value).toBe(false);
  });

  it('keeps the typed work when the save is refused, and says it was not saved', async () => {
    const row = ref<Form>({ name: 'a', seconds: 30 });
    const form = setup(row, () =>
      Promise.reject(new Error('no')));

    form.draft.value.name = 'typed';

    expect(await form.unsaved.save()).toBe(false);
    expect(form.draft.value.name).toBe('typed');
    expect(form.dirty.value).toBe(true);
  });
});
