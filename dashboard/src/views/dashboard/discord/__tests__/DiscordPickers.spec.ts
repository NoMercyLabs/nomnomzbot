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
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';

import { i18n } from '@/i18n';
import { dashboardNav } from '@/layouts/dashboard/navigation';
import { settingsNav } from '@/layouts/dashboard/settingsNavigation';

import DiscordView from '../DiscordView.vue';
import en from '../i18n/en.json';
import { dashboardDiscordRoute } from '../route';

const reason = 'The Discord bot is not set up on this bot server yet. The person who runs the bot server must add the Discord bot token.';

// What is wrong with a picker's error text: it must name the reason and show no config key or retry hint.
function plainProblems(text: string | null | undefined): string[] {
  const checks = {
    'does not name the reason': text?.includes(reason) !== true,
    'shows the config key': text?.includes('Discord:BotToken') === true,
    'offers a retry': text?.includes('Try again') === true,
  } as const satisfies Record<string, boolean>;

  return Object.entries(checks)
    .filter(([, wrong]) => wrong)
    .map(([problem]) => problem);
}

const connection = {
  id: 'conn1',
  broadcasterId: 'c1',
  guildId: 'g1',
  guildName: 'Stoney Guild',
  botInstalled: true,
  serverConsentStatus: 'approved',
  streamerEnabled: true,
  isLinkActive: true,
};

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: (): boolean => true }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string) => {
      if (path.endsWith('/discord/triggers'))
        return {
          data: { data: [
            {
              name: 'go_live',
              labelKey: 'dashboard.discord.triggers.go_live',
              placeholders: [],
            },
          ] },
          response: { status: 200 },
        };

      if (path.endsWith('/discord/connections'))
        return { data: { data: [connection] }, response: { status: 200 } };

      if (path.endsWith('/guild/channels/postable') || path.endsWith('/guild/roles'))
        return {
          error: {
            status: 'error',
            message: 'The Discord bot token is not configured on this server. Set Discord:BotToken (or DISCORD_BOT_TOKEN).',
            code: 'DISCORD_BOT_TOKEN_NOT_CONFIGURED',
          },
          response: { status: 500 },
        };

      return { data: { data: [] }, response: { status: 200 } };
    },
  },
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function open(): Promise<void> {
  mounted = mount(DiscordView, {
    attachTo: document.body,
    global: {
      plugins: [
        i18n,
        [
          VueQueryPlugin,
          { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) },
        ],
      ],
    },
  });

  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
}

describe('the Discord pickers when the server cannot read Discord', () => {
  it('the rule editor names the reason under the channel list, and the ping role says where to add one', async () => {
    await open();

    document.body.querySelector<HTMLElement>('[data-edit="go_live"]')!.click();
    await flushPromises();

    const editor = document.body.querySelector('[data-rule-editor]')!;
    const alerts = [...editor.querySelectorAll('[data-picker-error]')];

    // The ping roles are the bot's own list, so only the channel list fails with Discord.
    expect(alerts).toHaveLength(1);
    expect(alerts[0]?.getAttribute('role')).toBe('alert');
    expect(plainProblems(alerts[0]?.textContent)).toEqual([]);

    const channelField = editor.querySelector('[data-field="channel"]')?.closest('[data-slot="field"]');
    const roleField = editor.querySelector('[data-field="role"]')?.closest('[data-slot="field"]');

    expect(channelField?.contains(alerts[0] ?? null)).toBe(true);
    expect(roleField?.textContent).toContain(en.dashboard.discord.editor.noNotifyRoles);
  });

  it('the live role panel names the reason instead of an empty role list', async () => {
    await open();

    expect(
      plainProblems(document.body.querySelector('[data-live-role-panel] [data-picker-error]')?.textContent),
    ).toEqual([]);
  });

  it('the self-assign role editor names the reason', async () => {
    await open();

    document.body.querySelector<HTMLElement>('[data-add-role]')!.click();
    await flushPromises();

    expect(
      plainProblems(document.body.querySelector('[data-notify-role-editor] [data-picker-error]')?.textContent),
    ).toEqual([]);
  });
});

describe('where the Discord page lives', () => {
  it('opens under the settings with the settings sidebar', () => {
    expect(dashboardDiscordRoute.path).toBe('settings/discord');
    expect(dashboardDiscordRoute.name).toBe('dashboard-settings-discord');
    expect(dashboardDiscordRoute.meta.navMode).toBe('settings');
  });

  it('is listed in the settings connections, not in the main sidebar', () => {
    const main = dashboardNav.flatMap((group) => group.entries.map((entry) => entry.route));
    const connections = settingsNav.find((group) => group.key === 'settings.connections');

    expect(main.some((route) => route.includes('discord'))).toBe(false);
    expect(connections?.entries.map((entry) => entry.route)).toContain('dashboard-settings-discord');
  });
});
