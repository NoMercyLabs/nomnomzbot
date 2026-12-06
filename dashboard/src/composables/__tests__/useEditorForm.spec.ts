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
import { defineComponent, h, nextTick, ref, type Ref } from 'vue';

import { i18n } from '@/i18n';

import { useEditorForm } from '../useEditorForm';
import { joinPendingSaves } from '../usePendingSaves';

type Form = { name: string; seconds: string };

function setup(row: Ref<Form>, send: (form: Form) => Promise<void>) {
  const held: { editor?: ReturnType<typeof useEditorForm<Form>> } = {};

  mount(
    defineComponent({
      setup() {
        held.editor = useEditorForm<Form>({ saved: () => ({ ...row.value }), send });

        return () => null;
      },
    }),
    { global: { plugins: [i18n] } },
  );

  return held.editor!;
}

describe('useEditorForm', () => {
  it('is clean after a save the server stored a little differently', async () => {
    const row = ref<Form>({ name: 'a', seconds: '30' });
    const editor = setup(row, async (form) => {
      row.value = { name: form.name.trim(), seconds: '10' };
    });

    editor.form.value = { name: ' b ', seconds: '5' };
    expect(editor.dirtyCount.value).toBe(2);

    await editor.submit();
    await nextTick();

    expect(editor.form.value).toEqual({ name: 'b', seconds: '10' });
    expect(editor.dirtyCount.value).toBe(0);
  });

  it('follows a change made elsewhere while clean, and keeps the typed text while dirty', async () => {
    const row = ref<Form>({ name: 'a', seconds: '30' });
    const editor = setup(row, async () => undefined);

    row.value = { name: 'b', seconds: '30' };
    await nextTick();
    expect(editor.form.value.name).toBe('b');

    editor.form.value.name = 'typed';
    row.value = { name: 'c', seconds: '30' };
    await nextTick();

    expect(editor.form.value.name).toBe('typed');
  });

  it('keeps a refused draft when the row changes later', async () => {
    const row = ref<Form>({ name: 'a', seconds: '30' });
    const editor = setup(row, () =>
      Promise.reject(new Error('no')));

    editor.form.value.name = 'typed';
    await editor.submit();
    row.value = { name: 'c', seconds: '30' };
    await nextTick();

    expect(editor.failure.value).toBeDefined();
    expect(editor.form.value.name).toBe('typed');
  });

  // A list that shows the change before the server answers puts the old row back on a refusal.
  it('keeps the draft when a row shown as saved is put back after a refusal', async () => {
    const row = ref<Form>({ name: 'a', seconds: '30' });
    const editor = setup(row, async (form) => {
      row.value = { ...form };
      await nextTick();
      row.value = { name: 'a', seconds: '30' };

      throw new Error('no');
    });

    editor.form.value.name = 'typed';
    await editor.submit();
    await nextTick();

    expect(editor.failure.value).toBeDefined();
    expect(editor.form.value.name).toBe('typed');
    expect(editor.dirtyCount.value).toBe(1);
  });

  // Owner 2026-12-06: "why are there 2 save buttons?". The steps of a picked pipeline save with the editor's Save.
  it('takes a part like the steps of a picked pipeline into its one Save and Discard', async () => {
    const sent: Form[] = [];
    const typed = ref(true);
    const saves = ref(true);
    const held: { editor?: ReturnType<typeof useEditorForm<Form>>; joined?: boolean } = {};

    const Part = defineComponent({
      setup() {
        held.joined = joinPendingSaves({
          dirty: () => typed.value,
          save: async () => {
            typed.value = !saves.value;

            return saves.value;
          },
          discard: () => {
            typed.value = false;
          },
        });

        return () => null;
      },
    });

    mount(
      defineComponent({
        setup() {
          held.editor = useEditorForm<Form>({
            saved: () => ({ name: 'a', seconds: '30' }),
            send: async (form) => {
              sent.push({ ...form });
            },
          });

          return () =>
            h(Part);
        },
      }),
      { global: { plugins: [i18n] } },
    );

    const editor = held.editor!;

    expect(held.joined).toBe(true);
    expect(editor.dirtyCount.value).toBe(1);

    // Only the steps changed, so the row itself is not sent.
    await editor.submit();
    expect(editor.dirtyCount.value).toBe(0);
    expect(sent).toEqual([]);

    // Steps that could not save hold the row back too.
    typed.value = true;
    saves.value = false;
    editor.form.value.name = 'b';
    await editor.submit();
    expect(editor.dirtyCount.value).toBe(2);
    expect(sent).toEqual([]);

    editor.discard();
    expect(editor.dirtyCount.value).toBe(0);
  });
});
