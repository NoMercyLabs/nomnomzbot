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

import { QueryClient, useMutation, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { describe, expect, it } from 'vitest';
import { defineComponent, h, ref } from 'vue';

import { Switch } from '@/components/ui/switch';
import { i18n } from '@/i18n';

// A setting that saves at once: the switch shows the stored value, which changes only when the save worked.
function storedSwitch(send: () => Promise<void>): VueWrapper {
  const Host = defineComponent({
    setup: () => {
      const stored = ref<boolean>(false);
      const save = useMutation({
        mutationFn: send,
        onSuccess: () => {
          stored.value = true;
        },
      });

      return () => h(Switch, {
        'modelValue': stored.value,
        'onUpdate:modelValue': () => save.mutate(),
      });
    },
  });

  const queryClient = new QueryClient();

  return mount(Host, { global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] } });
}

describe('a switch that saves at once', () => {
  it('says Saved when the save worked', async () => {
    const wrapper = storedSwitch(() => Promise.resolve());

    await wrapper.get('[role="switch"]').trigger('click');
    await flushPromises();

    expect(wrapper.get('[role="switch"]').attributes('aria-checked')).toBe('true');
    expect(wrapper.get('[role="status"]').text()).toBe('Saved');
  });

  it('stands as before and does not say Saved when the save failed', async () => {
    const wrapper = storedSwitch(() => Promise.reject(new Error('refused')));

    await wrapper.get('[role="switch"]').trigger('click');
    await flushPromises();

    expect(wrapper.get('[role="switch"]').attributes('aria-checked')).toBe('false');
    expect(wrapper.get('[role="status"]').text()).toBe('');
  });
});
