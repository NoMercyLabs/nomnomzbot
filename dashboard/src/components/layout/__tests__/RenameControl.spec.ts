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
import { afterEach, describe, expect, it, vi } from 'vitest';

import RenameControl from '@/components/layout/RenameControl.vue';
import { i18n } from '@/i18n';

type Save = (name: string) => Promise<object | void>;

let mounted: VueWrapper | null = null;

afterEach(() => {
  mounted?.unmount();
  mounted = null;
});

function control(save: Save, canWrite = true): VueWrapper {
  mounted = mount(RenameControl, {
    props: {
      name: 'Welcome',
      canWrite,
      save,
    },
    global: { plugins: [i18n] },
  });

  return mounted;
}

async function openAndType(wrapper: VueWrapper, value: string): Promise<void> {
  await wrapper.get('[data-rename-open]').trigger('click');
  await wrapper.get('[data-rename-input]').setValue(value);
}

describe('RenameControl', () => {
  it('shows the name without a rename button when the viewer cannot write', () => {
    const wrapper = control(vi.fn<Save>(), false);

    expect(wrapper.get('[data-rename-name]').text()).toBe('Welcome');
    expect(wrapper.find('[data-rename-open]').exists()).toBe(false);
  });

  it('sends the trimmed new name to the page save and closes the field', async () => {
    const save = vi.fn<Save>().mockResolvedValue(undefined);
    const wrapper = control(save);

    await openAndType(wrapper, '  Greeting  ');
    await wrapper.get('form').trigger('submit');
    await flushPromises();

    expect(save).toHaveBeenCalledExactlyOnceWith('Greeting');
    expect(wrapper.find('[data-rename-input]').exists()).toBe(false);
  });

  it('keeps the field open and shows the refusal when the save is refused', async () => {
    const save = vi.fn<Save>().mockRejectedValue(new Error('A timer named Greeting already exists.'));
    const wrapper = control(save);

    await openAndType(wrapper, 'Greeting');
    await wrapper.get('form').trigger('submit');
    await flushPromises();

    expect(wrapper.find('[data-rename-input]').exists()).toBe(true);
    expect(wrapper.text()).toContain('Greeting already exists');
  });

  it('closes without a save when the name is unchanged', async () => {
    const save = vi.fn<Save>().mockResolvedValue(undefined);
    const wrapper = control(save);

    await openAndType(wrapper, 'Welcome');
    await wrapper.get('form').trigger('submit');
    await flushPromises();

    expect(save).not.toHaveBeenCalled();
    expect(wrapper.find('[data-rename-input]').exists()).toBe(false);
  });

  it('does not save a blank name', async () => {
    const wrapper = control(vi.fn<Save>());

    await openAndType(wrapper, '   ');

    expect(wrapper.get('[data-rename-save]').attributes('disabled')).toBeDefined();
  });
});
