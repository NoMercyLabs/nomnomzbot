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

import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';

import { i18n } from '@/i18n';

import ShieldToggle from '../ShieldToggle.vue';

const { mutate, refetch, narrow, held, read } = vi.hoisted(() => ({
  mutate: vi.fn<(on: boolean) => void>(),
  refetch: vi.fn<() => void>(),
  // What the status read answered: the state, or the failure.
  read: {
    on: false as boolean | undefined,
    error: null as Error | null,
  },
  narrow: { value: false },
  held: { keys: ['moderation:shieldmode:read', 'moderation:shieldmode:write'] },
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => held.keys.includes(key),
  }),
}));

vi.mock('@/api/shield', () => ({
  useShieldMode: () => ({
    data: ref(read.on),
    error: ref(read.error),
    refetch,
  }),
  useSetShieldMode: () => ({ mutate, isPending: ref(false) }),
}));

vi.mock('@/composables/useLayout', () => ({ useNarrowScreen: () => narrow }));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1'), current: ref({ displayName: 'Streamer' }) }),
}));

// Every toggle listens for the shortcut, so one left mounted would answer it a second time.
enableAutoUnmount(afterEach);

afterEach(() => {
  read.on = false;
  read.error = null;
});

describe('the Shield Mode toggle', () => {
  // A moderator below lead may not switch it; the toggle would only answer with a refusal.
  it('is not shown without moderation:shieldmode:write', () => {
    held.keys = ['moderation:shieldmode:read'];

    const wrapper = mount(ShieldToggle, { global: { plugins: [i18n] } });

    held.keys = ['moderation:shieldmode:read', 'moderation:shieldmode:write'];

    expect(wrapper.find('[data-slot="shield-toggle"]').exists()).toBe(false);
  });

  it('says what a press does while the shield is off', () => {
    const toggle = mount(ShieldToggle, { global: { plugins: [i18n] } }).get(
      '[data-slot="shield-toggle"]',
    );

    expect(toggle.text()).toBe('Turn shield on');
    expect(toggle.attributes('aria-label')).toBeUndefined();
  });

  it('keeps its place, unseen and unusable, until the state is known', () => {
    read.on = undefined;

    const toggle = mount(ShieldToggle, { global: { plugins: [i18n] } }).get(
      '[data-slot="shield-toggle"]',
    );

    expect(toggle.classes()).toContain('invisible');
    expect(toggle.attributes('disabled')).toBeDefined();
  });

  it('offers to read the status again when it did not load', async () => {
    read.on = undefined;
    read.error = new Error('offline');
    refetch.mockClear();
    const wrapper = mount(ShieldToggle, { global: { plugins: [i18n] } });

    await wrapper.get('[data-shield-retry]').trigger('click');

    expect(wrapper.find('[data-slot="shield-toggle"]').exists()).toBe(false);
    expect(wrapper.get('[data-shield-retry]').text()).toBe('Retry shield status');
    expect(refetch).toHaveBeenCalledTimes(1);
  });

  it('is a 36px control (h-9), not the 32px small one', () => {
    const classes: string = mount(ShieldToggle, { global: { plugins: [i18n] } })
      .get('[data-slot="shield-toggle"]')
      .classes()
      .join(' ');

    expect(classes).toContain('h-9');
    expect(classes).not.toContain('h-8');
  });

  // Stoney 2026-12-06: "make the panic button green for off and red for on".
  // Stoney 2026-12-24: the notifications are "hidden in the corner next to a bright green shield button". Off asks
  // nothing of anyone, so only its icon is green; on fills the whole button red.
  it('has a green icon on a quiet button when off and is filled red when on', () => {
    const classes: string = mount(ShieldToggle, { global: { plugins: [i18n] } })
      .get('[data-slot="shield-toggle"]')
      .classes()
      .join(' ');

    expect(classes.split(' ')).toEqual(expect.arrayContaining([
      '[&_svg]:text-success',
      'aria-pressed:[&_svg]:text-current',
      'aria-pressed:border-destructive',
      'aria-pressed:bg-destructive',
      'aria-pressed:text-destructive-foreground',
    ]));

    expect(classes.split(' ')).not.toContain('text-success');
    expect(classes.split(' ')).not.toContain('border-success');

    expect(classes.split(' ')).not.toContain('text-(--kit-danger)');
    expect(classes).not.toContain('text-(--kit-action-text)');
  });

  it('draws a 20px icon (size-5) inside the 36px control', () => {
    const icon = mount(ShieldToggle, { global: { plugins: [i18n] } }).get(
      '[data-slot="shield-toggle"] svg',
    );

    expect(icon.classes()).toContain('size-5');
  });

  it('writes at once on a wide screen', async () => {
    narrow.value = false;
    mutate.mockClear();
    const wrapper = mount(ShieldToggle, { global: { plugins: [i18n] } });

    await wrapper.get('[data-slot="shield-toggle"]').trigger('click');

    expect(mutate).toHaveBeenCalledExactlyOnceWith(true);
  });

  it('flips the state on Ctrl+Shift+S from anywhere', () => {
    narrow.value = false;
    mutate.mockClear();
    const wrapper = mount(ShieldToggle, { global: { plugins: [i18n] } });

    document.dispatchEvent(new KeyboardEvent('keydown', {
      key: 'S',
      ctrlKey: true,
      shiftKey: true,
    }));

    expect(mutate).toHaveBeenCalledExactlyOnceWith(true);
    wrapper.unmount();
  });

  it('ignores Ctrl+S without Shift', () => {
    narrow.value = false;
    mutate.mockClear();
    const wrapper = mount(ShieldToggle, { global: { plugins: [i18n] } });

    document.dispatchEvent(new KeyboardEvent('keydown', { key: 's', ctrlKey: true }));

    expect(mutate).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it('does nothing on the shortcut without moderation:shieldmode:write', () => {
    held.keys = ['moderation:shieldmode:read'];
    mutate.mockClear();
    const wrapper = mount(ShieldToggle, { global: { plugins: [i18n] } });

    document.dispatchEvent(new KeyboardEvent('keydown', {
      key: 'S',
      ctrlKey: true,
      shiftKey: true,
    }));

    held.keys = ['moderation:shieldmode:read', 'moderation:shieldmode:write'];

    expect(mutate).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it('asks first on a phone, names the effect, and writes only after the confirm', async () => {
    narrow.value = true;
    mutate.mockClear();
    const wrapper = mount(ShieldToggle, { global: { plugins: [i18n] }, attachTo: document.body });

    await wrapper.get('[data-slot="shield-toggle"]').trigger('click');
    await flushPromises();

    expect(mutate).not.toHaveBeenCalled();
    expect(document.body.textContent).toContain('Turn Shield mode on for Streamer?');

    document.body.querySelector<HTMLElement>('[data-confirm-action]')?.click();
    await flushPromises();

    expect(mutate).toHaveBeenCalledExactlyOnceWith(true);
    wrapper.unmount();
  });
});
