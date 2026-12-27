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

import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { mount, type VueWrapper } from '@vue/test-utils';
import { describe, expect, it, vi } from 'vitest';

import { setupWizardKey } from '@/api/setup';
import AppGuide from '@/components/layout/AppGuide.vue';
import { appGuideOf } from '@/components/layout/appGuides';
import { i18n } from '@/i18n';
import en from '@/i18n/locales/en.json';
import nl from '@/i18n/locales/nl.json';

const bot = 'https://bot.example/api/v1';

// Every provider the bot can keep an app for, with the addresses its sign-ins really come back to.
const addresses: Record<string, string[]> = {
  twitch: [`${bot}/auth/twitch/callback`],
  kick: [`${bot}/auth/kick/callback`, `${bot}/webhooks/kick`],
  youtube: [`${bot}/auth/youtube/callback`, `${bot}/integrations/youtube/callback`],
  twitter: [`${bot}/auth/twitter/callback`],
  spotify: [`${bot}/integrations/spotify/callback`],
  discord: [`${bot}/integrations/discord/callback`],
  patreon: [`${bot}/integrations/patreon/callback`],
  shopify: [`${bot}/integrations/shopify/callback`],
  treatstream: [`${bot}/integrations/treatstream/callback`],
};

function guide(provider: string, address: string = bot): VueWrapper {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { staleTime: Infinity } },
  });

  queryClient.setQueryData(setupWizardKey, {
    steps: [{ instructions: [`Set it to exactly: ${address}/auth/twitch/callback`] }],
  });

  return mount(AppGuide, {
    props: { provider, admin: true },
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] },
  });
}

describe('AppGuide', () => {
  it.each(Object.keys(addresses))('%s: a page to open and the exact addresses to paste', (provider) => {
    const wrapper = guide(provider);

    expect(wrapper.find('a[target="_blank"]').exists()).toBe(true);
    expect(wrapper.findAll('code').map((code) => code.text())).toEqual(addresses[provider]);
  });

  it.each(Object.keys(addresses))('%s: every step has words in English and Dutch', (provider) => {
    const keys = new Set(appGuideOf(provider, true).map((step) => step.key));

    for (const words of [en, nl]) {
      const guides: Record<string, string | Record<string, string>> = words.common.appGuide;

      expect(new Set(Object.keys(guides[provider] ?? {}))).toEqual(keys);
    }
  });

  it('starts the Kick app with the account of the bot, and names every right the bot asks for', () => {
    const steps = guide('kick').findAll('li').map((item) => item.text());

    expect(steps[0]).toContain('Sign in to Kick with the account of your bot');

    expect(steps.find((step) => step.includes('user:read'))).toContain(
      'user:read, chat:write, channel:read, channel:write, moderation:ban, ' +
      'moderation:chat_message:manage and events:subscribe',
    );
  });

  it('gives Spotify the loopback address for a bot on localhost', () => {
    const wrapper = guide('spotify', 'http://localhost:5080/api/v1');

    expect(wrapper.get('code').text())
      .toBe('http://127.0.0.1:5080/api/v1/integrations/spotify/callback');
  });

  it('copies the redirect address', async () => {
    const writeText = vi.fn<(text: string) => Promise<void>>(async () => undefined);

    vi.stubGlobal('navigator', { clipboard: { writeText } });
    await guide('spotify').get('[data-copy-link]').trigger('click');
    vi.unstubAllGlobals();

    expect(writeText).toHaveBeenCalledWith(`${bot}/integrations/spotify/callback`);
  });
});
