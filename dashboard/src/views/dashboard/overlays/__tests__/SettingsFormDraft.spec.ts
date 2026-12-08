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

// The settings form beside the code editor's preview: it tells every change, and starts with the changes a closed
// form left unsaved, also when its fields load later.
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { describe, expect, it } from 'vitest';

import type { WidgetSettingsField } from '@/api/widgets';
import { i18n } from '@/i18n';
import type { JsonObject } from '@/lib/json';

import SettingsForm from '../components/SettingsForm.vue';

const fields: WidgetSettingsField[] = [
  {
    key: 'title',
    label: { key: 't.title', text: 'Title' },
    type: 'text',
    group: { key: 't.content', text: 'Content' },
    default: 'Default',
  } as WidgetSettingsField,
];

const labels = {
  title: 'Settings',
  unsaved: 'Not saved',
  allSaved: 'All saved',
  saved: 'Saved',
  failed: 'Failed',
  save: 'Save',
} as const;

function mountForm(props: { fields: WidgetSettingsField[]; unsaved?: JsonObject }): VueWrapper {
  return mount(SettingsForm, {
    props: {
      saved: { title: 'Stored', hidden: 5 },
      owner: 'w1',
      canWrite: true,
      labels,
      save: async () => undefined,
      ...props,
    },
    global: { plugins: [i18n] },
  });
}

const titleInput = (form: VueWrapper) => form.get<HTMLInputElement>('[data-setting="title"] input');

describe('the settings form draft', () => {
  it('tells every value after a change, with the keys it does not list', async () => {
    const form = mountForm({ fields });

    await titleInput(form).setValue('New');
    await titleInput(form).trigger('change');

    expect(form.emitted('change')?.at(-1)).toEqual([{ title: 'New', hidden: 5 }, true]);
  });

  it('keeps a changed value when the code changes the fields, and shows a new default', async () => {
    const speed = (start: number) => ({
      ...fields[0],
      key: 'speed',
      type: 'number',
      default: start,
    }) as WidgetSettingsField;
    const form = mountForm({ fields: [...fields, speed(5)] });

    await titleInput(form).setValue('Mine');
    await titleInput(form).trigger('change');
    await form.setProps({ fields: [...fields, speed(8)], unsaved: { title: 'Mine', speed: 5 } });

    expect(titleInput(form).element.value).toBe('Mine');

    expect(form.emitted('change')?.at(-1)).toEqual([{
      title: 'Mine',
      hidden: 5,
      speed: 8,
    }, true]);
  });

  it('starts with the unsaved changes, also when the fields load later', async () => {
    const form = mountForm({ fields: [], unsaved: { title: 'Kept', hidden: 5 } });

    await form.setProps({ fields });
    await flushPromises();

    expect(titleInput(form).element.value).toBe('Kept');
    expect(form.get<HTMLButtonElement>('[data-save]').element.disabled).toBe(false);
    expect(form.emitted('change')).toBeUndefined();
  });
});
