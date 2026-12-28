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

import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, describe, expect, it } from 'vitest';
import { defineComponent, ref } from 'vue';

import FormDialog from '@/components/layout/FormDialog.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import { Field, FieldInfo } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { i18n } from '@/i18n';

let mounted: VueWrapper | null = null;

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

// A form as the pages build it: a needed name with a hint, and a number with a range.
async function form() {
  const name = ref<string>('');
  const amount = ref<number>(50);
  const error = ref<string | undefined>(undefined);
  const sent = ref<number>(0);

  mounted = mount(defineComponent({
    components: {
      Field,
      FieldInfo,
      FormDialog,
      Input,
      NumberInput,
    },
    setup: () => ({
      name,
      amount,
      error,
      sent,
    }),
    template: `
      <FormDialog open title="New" action="Save" :error="error" @submit="sent += 1">
        <Field><FieldInfo>The name in chat</FieldInfo><Input id="name" v-model="name" required /></Field>
        <Field><NumberInput id="amount" v-model="amount" :min="1" :max="10" /></Field>
      </FormDialog>`,
  }), {
    attachTo: document.body,
    global: { plugins: [i18n] },
  });

  await flushPromises();

  return {
    name,
    amount,
    error,
    sent,
  };
}

function box(id: string): HTMLInputElement {
  return document.body.querySelector(`#${id}`) as HTMLInputElement;
}

function messages(): string[] {
  return [...document.body.querySelectorAll('[data-slot="field-error"]')]
    .map((message) => message.textContent.trim());
}

async function type(id: string, value: string): Promise<void> {
  box(id).value = value;
  box(id).dispatchEvent(new Event('input', { bubbles: true }));
  await flushPromises();
}

async function save(): Promise<void> {
  (document.body.querySelector('[data-form-action]') as HTMLButtonElement).click();
  await flushPromises();
}

const required = i18n.global.t('common.wrong.required');

describe('useTouched', () => {
  it('stays quiet until a needed field is left, and goes quiet again once it is filled in', async () => {
    await form();
    box('name').focus();
    await flushPromises();

    expect(messages()).toEqual([]);

    box('amount').focus();
    await flushPromises();

    expect(messages()).toEqual([required]);

    await type('name', 'Nomz');

    expect(messages()).toEqual([]);
  });

  it('shows the rule under each wrong field on Save, goes to the first one and sends nothing', async () => {
    const { name, amount, sent } = await form();

    await save();

    expect(messages()).toEqual([
      required,
      i18n.global.t('common.wrong.between', { min: 1, max: 10 }),
    ]);

    expect(document.activeElement).toBe(box('name'));
    expect(sent.value).toBe(0);

    name.value = 'Nomz';
    amount.value = 5;
    await flushPromises();
    await save();

    expect(sent.value).toBe(1);
  });

  it('reads the hint and the message out with the box', async () => {
    await form();
    await save();

    const spoken = (box('name').getAttribute('aria-describedby') ?? '')
      .split(' ')
      .map((id) => document.getElementById(id)?.textContent.trim());

    expect(spoken).toEqual(['The name in chat', required]);
    expect(box('name').getAttribute('aria-invalid')).toBe('true');
  });

  it('keeps the last number of an emptied box and shows it again when the person leaves', async () => {
    const { amount } = await form();

    box('amount').focus();
    await type('amount', '7');
    await type('amount', '');

    expect(amount.value).toBe(7);

    box('name').focus();
    await flushPromises();

    expect(box('amount').value).toBe('7');
  });

  it('takes the error of the last send away on the next edit, and shows the next one', async () => {
    const { error } = await form();

    error.value = 'That name is taken.';
    await flushPromises();

    expect(document.body.querySelector('[data-form-error]')).not.toBeNull();

    await type('name', 'Other');

    expect(document.body.querySelector('[data-form-error]')).toBeNull();

    error.value = 'That name is taken too.';
    await flushPromises();

    expect(document.body.querySelector('[data-form-error]')?.textContent).toContain('taken too');
  });
});
