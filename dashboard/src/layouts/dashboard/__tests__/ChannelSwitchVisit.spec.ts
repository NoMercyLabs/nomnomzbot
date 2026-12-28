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

import { flushPromises, mount } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import { i18n } from '@/i18n';

import ChannelSwitch from '../ChannelSwitch.vue';

vi.mock('@/api/channels', () => ({
  useChannelDirectory: () => ({
    data: ref([
      {
        id: 'c1',
        login: 'kitte',
        displayName: 'Kitte',
        profileImageUrl: null,
        isLive: true,
      },
      {
        id: '12826',
        login: 'twitch',
        displayName: 'Twitch',
        profileImageUrl: null,
        isLive: false,
        onBot: false,
      },
    ]),
    isFetching: ref(false),
    isError: ref(false),
  }),
}));

vi.mock('@/api/viewAs', () => ({ useViewAs: () => ({ role: ref('') }) }));

const choose = vi.hoisted(() => vi.fn<(row: { login: string }) => Promise<boolean>>());

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({
    channels: ref([
      {
        kind: 'own',
        provider: 'twitch',
        login: 'stoney',
        displayName: 'Stoney',
        profileImageUrl: null,
        isLive: false,
        channelId: 'own1',
      },
      {
        kind: 'moderated',
        provider: 'twitch',
        login: 'alpha',
        displayName: 'Alpha',
        profileImageUrl: null,
        isLive: true,
        channelId: null,
      },
      {
        kind: 'moderated',
        provider: 'twitch',
        login: 'beta',
        displayName: 'Beta',
        profileImageUrl: null,
        isLive: false,
        channelId: 'beta1',
      },
    ]),
    current: ref({
      kind: 'own',
      provider: 'twitch',
      login: 'stoney',
      displayName: 'Stoney',
      profileImageUrl: null,
      isLive: false,
      channelId: 'own1',
    }),
    isPending: ref(false),
    choose,
  }),
}));

function buildRouter() {
  const page = { template: '<div />' };

  return createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/app/u/:channel/commands',
        name: 'commands',
        component: page,
      },
      {
        path: '/app/u/:channelName',
        name: 'u:dashboard-home',
        component: page,
      },
      {
        path: '/me/:channel',
        name: 'viewer-me',
        component: page,
      },
      {
        path: '/me/:channel/chat',
        name: 'viewer-chat',
        component: page,
      },
      {
        path: '/me/:channel/twitch',
        name: 'viewer-external-chat',
        component: page,
      },
    ],
  });
}

beforeEach(() => {
  localStorage.clear();
  choose.mockReset();
  choose.mockResolvedValue(true);
});

afterEach(() => {
  document.body.innerHTML = '';
});

describe('the channel switch Visit a channel group on a page that is not chat', () => {
  async function openSwitch() {
    const router = buildRouter();

    await router.push('/app/u/stoney/commands');
    await router.isReady();

    const wrapper = mount(ChannelSwitch, {
      attachTo: document.body,
      global: { plugins: [i18n, router] },
    });

    await wrapper.get('[data-slot="channel-switch"]').trigger('click');
    await flushPromises();

    return { router, wrapper };
  }

  it('lists the directory channels under their own heading beside the own channel', async () => {
    const { wrapper } = await openSwitch();

    expect(document.body.textContent).toContain('Visit a channel');

    expect(document.body.querySelector('[data-slot="directory-channel"]')?.textContent).toContain(
      'Kitte',
    );

    wrapper.unmount();
  });

  it('pins the picked managed channel before the address moves, so one pick is enough', async () => {
    const { router, wrapper } = await openSwitch();
    const addressAtPin: string[] = [];

    choose.mockImplementation(async () => {
      addressAtPin.push(router.currentRoute.value.fullPath);

      return true;
    });

    document.body.querySelector<HTMLElement>('[data-slot="command-item"]')?.click();
    await flushPromises();

    expect(addressAtPin).toEqual(['/app/u/stoney/commands']);

    wrapper.unmount();
  });

  it('ends on the last pick when the first pick answers late and was not applied', async () => {
    const { router, wrapper } = await openSwitch();
    let answerFirst: (applied: boolean) => void = () => undefined;

    choose.mockImplementationOnce(
      () => new Promise<boolean>((resolve) => {
        answerFirst = resolve;
      }),
    );

    const items = document.body.querySelectorAll<HTMLElement>('[data-slot="command-item"]');
    const alpha = [...items].find((item) => item.textContent?.includes('Alpha'));
    const beta = [...items].find((item) => item.textContent?.includes('Beta'));

    alpha?.click();
    await flushPromises();
    beta?.click();
    await flushPromises();

    answerFirst(false);
    await flushPromises();

    expect(router.currentRoute.value.fullPath).toBe('/app/u/beta');

    wrapper.unmount();
  });

  it('opens an on-bot channel at its chat /me/<login>/chat', async () => {
    const { router, wrapper } = await openSwitch();

    document.body.querySelector<HTMLElement>('[data-slot="directory-channel"]')?.click();
    await flushPromises();

    expect(router.currentRoute.value.fullPath).toBe('/me/kitte/chat');

    wrapper.unmount();
  });

  it('opens an off-bot channel at its Twitch chat /me/<login>/twitch?id=<twitch id>', async () => {
    const { router, wrapper } = await openSwitch();

    document.body.querySelector<HTMLElement>('[data-slot="twitch-channel"]')?.click();
    await flushPromises();

    expect(router.currentRoute.value.fullPath).toBe('/me/twitch/twitch?id=12826');

    wrapper.unmount();
  });
});
