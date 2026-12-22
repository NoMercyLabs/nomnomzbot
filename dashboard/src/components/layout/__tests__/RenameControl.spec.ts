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
type Consequences = () => Promise<string[]>;

let mounted: VueWrapper | null = null;

afterEach(() => {
  mounted?.unmount();
  mounted = null;
});

function control(save: Save, canWrite = true, consequences?: Consequences): VueWrapper {
  mounted = mount(RenameControl, {
    props: {
      name: 'Welcome',
      canWrite,
      save,
      consequences,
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

  it('shows what the old name still holds before the save and saves only when asked', async () => {
    const save = vi.fn<Save>().mockResolvedValue(undefined);
    const consequences = vi.fn<Consequences>().mockResolvedValue(['1 commands: hello', '2 pipeline steps: Greetings']);
    const wrapper = control(save, true, consequences);

    await wrapper.get('[data-rename-open]').trigger('click');
    await flushPromises();

    expect(consequences).toHaveBeenCalledOnce();
    expect(wrapper.get('[data-rename-warning]').text()).toContain('1 commands: hello');
    expect(wrapper.get('[data-rename-warning]').text()).toContain('2 pipeline steps: Greetings');
    expect(save).not.toHaveBeenCalled();

    await wrapper.get('[data-rename-input]').setValue('Greeting');
    await wrapper.get('form').trigger('submit');
    await flushPromises();

    expect(save).toHaveBeenCalledExactlyOnceWith('Greeting');
  });

  it('shows no warning when nothing uses the old name', async () => {
    const wrapper = control(vi.fn<Save>(), true, vi.fn<Consequences>().mockResolvedValue([]));

    await wrapper.get('[data-rename-open]').trigger('click');
    await flushPromises();

    expect(wrapper.find('[data-rename-warning]').exists()).toBe(false);
  });

  it('does not save while the check failed and shows why', async () => {
    const save = vi.fn<Save>();
    const brokenCheck = vi.fn<Consequences>().mockRejectedValue(new Error('The check broke.'));
    const wrapper = control(save, true, brokenCheck);

    await openAndType(wrapper, 'Greeting');
    await flushPromises();
    await wrapper.get('form').trigger('submit');
    await flushPromises();

    expect(wrapper.text()).toContain('The check broke.');
    expect(wrapper.get('[data-rename-save]').attributes('disabled')).toBeDefined();
    expect(save).not.toHaveBeenCalled();
  });

  it('does not save a blank name', async () => {
    const wrapper = control(vi.fn<Save>());

    await openAndType(wrapper, '   ');

    expect(wrapper.get('[data-rename-save]').attributes('disabled')).toBeDefined();
  });
});
