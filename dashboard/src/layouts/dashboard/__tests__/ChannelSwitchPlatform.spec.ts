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

// One owner can have a Twitch and a YouTube channel with the same name and picture: the switcher says which is which.
import { flushPromises, mount } from '@vue/test-utils';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import { i18n } from '@/i18n';

import ChannelSwitch from '../ChannelSwitch.vue';

vi.mock('@/api/channels', () => ({
  useChannelDirectory: () => ({
    data: ref([]),
    isFetching: ref(false),
    isError: ref(false),
  }),
}));

vi.mock('@/api/viewAs', () => ({ useViewAs: () => ({ role: ref('') }) }));

vi.mock('@/composables/useCurrentChannel', () => {
  const twin = (provider: string, channelId: string) => ({
    kind: 'own',
    login: 'stoney',
    displayName: 'Stoney',
    profileImageUrl: null,
    isLive: false,
    provider,
    channelId,
  });

  return {
    useCurrentChannel: () => ({
      channels: ref([twin('twitch', 'own1'), twin('youtube', 'own2')]),
      current: ref(twin('youtube', 'own2')),
      isPending: ref(false),
      choose: vi.fn<() => Promise<boolean>>(),
    }),
  };
});

afterEach(() => {
  document.body.innerHTML = '';
});

async function mountSwitcher() {
  const page = { template: '<div />' };
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/app', component: page }],
  });

  await router.push('/app');

  return mount(ChannelSwitch, {
    attachTo: document.body,
    global: { plugins: [i18n, router] },
  });
}

describe('the channel switcher and two channels of one owner', () => {
  it('lets the open list grow and wraps a long name to two lines instead of cutting it', async () => {
    const wrapper = await mountSwitcher();

    await wrapper.get('[data-slot="channel-switch"]').trigger('click');
    await flushPromises();

    const list = document.body.querySelector('[data-slot="popover-content"]')!;
    const name = document.body.querySelector('[data-channel-name]')!;

    expect(list.className).toContain('w-max');
    expect(name.className).toContain('line-clamp-2');
    expect(name.className).not.toContain('truncate');

    wrapper.unmount();
  });

  // A voice user says what they see, so the spoken name may not replace the visible one.
  it('speaks the visible channel name before what the switcher does', async () => {
    const wrapper = await mountSwitcher();
    const trigger = wrapper.get('[data-slot="channel-switch"]');

    expect(trigger.attributes('aria-label')).toBeUndefined();
    expect(trigger.text()).toMatch(/Stoney.*Switch channel/s);
    expect(trigger.get('[data-slot="avatar"]').attributes('aria-hidden')).toBe('true');

    wrapper.unmount();
  });

  it('names the platform on each entry and on the closed switcher', async () => {
    const wrapper = await mountSwitcher();
    const trigger = wrapper.get('[data-slot="channel-switch"]');

    expect(trigger.text()).toContain('YouTube');
    expect(trigger.find('[data-platform-mark]').exists()).toBe(true);

    await trigger.trigger('click');
    await flushPromises();

    const labels = [...document.body.querySelectorAll('[data-slot="command-item"]')].map((item) =>
      item.textContent?.replace(/\s+/g, ''));

    expect(labels).toEqual(['STStoneyTwitchOffline', 'STStoneyYouTubeOffline']);

    wrapper.unmount();
  });
});
