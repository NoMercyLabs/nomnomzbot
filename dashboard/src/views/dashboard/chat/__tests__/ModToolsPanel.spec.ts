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
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { createI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import type { MassBanBatch } from '@/api/massBanLists';
import type { MassBanChannel } from '@/api/massBanOptIn';
import type { ChatSettings } from '@/api/modTools';
import globalEn from '@/i18n/locales/en.json';

import ModToolsPanel from '../components/ModToolsPanel.vue';
import en from '../i18n/en.json';

type Reply = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};
type Request = { body?: unknown };

const http = vi.hoisted(() => ({
  GET: vi.fn<(path: string) => Promise<Reply>>(),
  PUT: vi.fn<(path: string, request: Request) => Promise<Reply>>(),
  POST: vi.fn<(path: string, request: Request) => Promise<Reply>>(),
}));

vi.mock('@/api/client', () => ({ client: http }));
vi.mock('vue-sonner', () => ({ toast: { error: vi.fn<(message: string) => void>(), success: vi.fn<(message: string) => void>() } }));
const held = vi.hoisted(() => ({ denied: new Set<string>() }));

vi.mock('@/api/access', () => ({ useChannelAccess: () => ({ can: (key: string) => !held.denied.has(key) }) }));

const initial = {
  slowMode: false,
  slowModeDelay: 30,
  subscriberOnly: false,
  emotesOnly: false,
  followersOnly: false,
  followersOnlyDuration: 10,
  uniqueChatMode: false,
  nonModeratorChatDelay: false,
  nonModeratorChatDelayDuration: 2,
} as const satisfies ChatSettings;
const ok = { status: 200, ok: true } as const;
const raid = {
  id: 'raid',
  raiderTwitchUserId: '123',
  raiderLogin: 'raider',
  raiderDisplayName: 'Raider',
  viewerCount: 1,
  earlierRaidCount: 0,
  isBanned: false,
  isNetworkBlocked: true,
  verdict: 'hostile',
  occurredAt: '2026-10-14T00:00:00Z',
};

let raidList: unknown[] = [raid];
let removal = { enabled: false, applies: false };
let everywhere = false;
let lockdown: unknown[] = [];
let protection: unknown[] = [];
let massBanBatches: MassBanBatch[] = [];

const massBanBatch = (batchId: string, extra: Partial<MassBanBatch>) => ({
  batchId,
  channelLogin: 'mine',
  requestedBy: 'stern_mod',
  startedByYou: true,
  requestedAt: '2026-12-27T20:00:00Z',
  completedAt: '2026-12-27T20:01:00Z',
  total: 3,
  banned: 3,
  failed: 0,
  retrying: 0,
  waiting: 0,
  targets: [],
  ...extra,
});

const massBanChannel = (broadcasterLogin: string, extra: Partial<MassBanChannel>) => ({
  broadcasterId: `id-${broadcasterLogin}`,
  broadcasterLogin,
  status: 'banning',
  isOwnChannel: false,
  isAttacked: false,
  isLive: false,
  usesBot: true,
  ...extra,
});

// As the bot sends them: `optIn` is left out for a channel nobody switched on.
const massBanChannels = [
  massBanChannel('zoe', { optIn: 'owner' }),
  massBanChannel('never_asked', { status: 'not_opted_in' }),
  massBanChannel('no_bot', { status: 'not_opted_in', usesBot: false }),
  massBanChannel('live_one', {
    status: 'awaiting_approval',
    optIn: 'owner',
    isLive: true,
  }),
  massBanChannel('mine', { optIn: 'own', isOwnChannel: true }),
];

function answerFor(path: string): unknown {
  if (path.includes('mass-ban/channels'))
    return massBanChannels;

  if (path.includes('mass-ban/batches'))
    return massBanBatches;

  if (path.includes('auth/me'))
    return { username: 'stern_mod', displayName: 'Stern_Mod' };

  if (path.includes('users/me/own-name-spam-removal'))
    return { enabled: everywhere };

  if (path.includes('raid-assessments'))
    return raidList;

  if (path.includes('own-name-removal'))
    return removal;

  if (path.includes('spam-defense/lockdown'))
    return lockdown;

  if (path.includes('protection-status'))
    return { checks: protection };

  if (path.includes('roles/effective'))
    return { heldActionKeys: [] };

  return initial;
}

function setup() {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const pinia = createPinia();

  setActivePinia(pinia);
  const wrapper = mount(ModToolsPanel, {
    props: { channelId: 'channel', channelName: 'streamer' },
    global: {
      plugins: [pinia, [VueQueryPlugin, { queryClient: queries }], createI18n({
        legacy: false,
        locale: 'en',
        messages: { en: { ...en, common: { spamEverywhere: globalEn.common.spamEverywhere } } },
      })],
    },
  });

  return { wrapper, queries };
}

beforeEach(() => {
  http.GET.mockReset();
  http.PUT.mockReset();
  http.POST.mockReset();
  vi.mocked(toast.error).mockClear();
  raidList = [raid];
  removal = { enabled: false, applies: false };
  everywhere = false;
  held.denied.clear();
  lockdown = [];
  protection = [];
  massBanBatches = [];

  http.GET.mockImplementation(async (path) => ({ data: { data: answerFor(path) }, response: ok }));

  http.PUT.mockResolvedValue({ data: { data: { ...initial, slowMode: true } }, response: ok });
  http.POST.mockResolvedValue({ response: ok });
});

describe('Mod tools', () => {
  it('sends the complete PUT body for a mode and restores the previous state on failure', async () => {
    let reject: (reason: Error) => void = () => {};

    http.PUT.mockImplementation(() => new Promise<Reply>((_resolve, fail) => {
      reject = fail;
    }));

    const { wrapper, queries } = setup();

    await flushPromises();
    await wrapper.find('[data-mode="slowMode"]').trigger('click');
    await flushPromises();

    expect(http.PUT).toHaveBeenCalledWith(
      '/api/v{version}/channels/{channelId}/chat/settings',
      expect.objectContaining({ body: { ...initial, slowMode: true } }),
    );

    expect(queries.getQueryData(['channels', 'channel', 'chat-settings'])).toEqual({ ...initial, slowMode: true });

    reject(new Error('network'));
    await flushPromises();

    expect(queries.getQueryData(['channels', 'channel', 'chat-settings'])).toEqual(initial);

    // The toast comes a moment later; left alone it lands in the next test and is counted there.
    await vi.waitFor(() => expect(toast.error).toHaveBeenCalledTimes(1));
    wrapper.unmount();
  });

  it('shows the bot reason in a toast when a toggle is refused, and keeps the saved value', async () => {
    http.PUT.mockResolvedValue({
      error: { message: 'Slow mode needs a delay of at least 3 seconds.' },
      response: { status: 400, ok: false },
    });

    const { wrapper, queries } = setup();

    await flushPromises();
    await wrapper.find('[data-mode="slowMode"]').trigger('click');
    await flushPromises();

    await vi.waitFor(() =>
      expect(toast.error).toHaveBeenCalledWith(
        'Not saved: Save chat modes',
        expect.objectContaining({
          description: expect.stringContaining('Slow mode needs a delay of at least 3 seconds.'),
        }),
      ),
    );

    expect(toast.error).toHaveBeenCalledTimes(1);
    expect(queries.getQueryData(['channels', 'channel', 'chat-settings'])).toEqual(initial);
    wrapper.unmount();
  });

  it('shows a field error for out-of-range input and sends nothing', async () => {
    const { wrapper } = setup();

    await flushPromises();

    const input = wrapper.find<HTMLInputElement>('[data-duration="slowMode"]');

    await input.setValue('500');
    await input.trigger('change');
    await input.trigger('focusout');
    await flushPromises();

    expect(http.PUT).not.toHaveBeenCalled();
    expect(wrapper.find('[data-slot="field-error"]').text()).toBe('Enter 3 to 120 seconds.');
    wrapper.unmount();
  });

  it('accepts 0 for followers-only', async () => {
    const { wrapper } = setup();

    await flushPromises();

    const input = wrapper.find<HTMLInputElement>('[data-duration="followersOnly"]');

    expect(input.attributes('min')).toBe('0');
    await input.setValue('0');
    await input.trigger('change');
    await flushPromises();

    expect(http.PUT).toHaveBeenCalledWith(
      '/api/v{version}/channels/{channelId}/chat/settings',
      expect.objectContaining({ body: { ...initial, followersOnlyDuration: 0 } }),
    );

    wrapper.unmount();
  });

  it('only clears chat or mass bans assessed hostile accounts after confirmation', async () => {
    const { wrapper } = setup();

    await flushPromises();
    await wrapper.findAll('button').find((button) => button.text().includes('Clear chat'))?.trigger('click');
    expect(http.POST).not.toHaveBeenCalled();
    await document.querySelector<HTMLButtonElement>('[data-confirm-action]')?.click();
    await flushPromises();

    expect(http.POST).toHaveBeenCalledWith(
      '/api/v{version}/channels/{channelId}/moderation/chat/clear',
      expect.anything(),
    );

    http.POST.mockClear();
    await wrapper.findAll('button').find((button) => button.text().includes('Mass ban'))?.trigger('click');
    expect(http.POST).not.toHaveBeenCalled();

    // The batch bans in the moderator's own channel and only restricts in the others.
    expect(document.body.textContent).toContain(
      'banned in your own channel and restricted in the other participating channels',
    );

    await document.querySelector<HTMLButtonElement>('[data-confirm-action]')?.click();
    await flushPromises();

    expect(http.POST).toHaveBeenCalledWith(
      '/api/v{version}/channels/{channelId}/moderation/actions/mass-ban',
      expect.objectContaining({
        body: { targets: [{ twitchUserId: '123' }], confirmedCount: 1 },
      }),
    );

    wrapper.unmount();
  });

  it('sends the number the confirm showed, so a raid list that grew after the confirm opened is refused by the server', async () => {
    const { wrapper, queries } = setup();

    await flushPromises();
    await wrapper.findAll('button').find((button) => button.text().includes('Mass ban'))?.trigger('click');
    await flushPromises();

    expect(document.body.textContent).toContain('Mass ban 1 different accounts');

    const second = {
      ...raid,
      id: 'raid2',
      raiderTwitchUserId: '456',
    };

    raidList = [raid, second];
    await queries.invalidateQueries();
    await flushPromises();
    await document.querySelector<HTMLButtonElement>('[data-confirm-action]')?.click();
    await flushPromises();

    expect(http.POST).toHaveBeenCalledWith(
      '/api/v{version}/channels/{channelId}/moderation/actions/mass-ban',
      expect.objectContaining({
        body: { targets: [{ twitchUserId: '123' }, { twitchUserId: '456' }], confirmedCount: 1 },
      }),
    );

    wrapper.unmount();
  });

  it('shows the mass ban only to a user who holds the mass-ban action, not only the single ban', async () => {
    held.denied.add('moderation:massban');
    const banOnly = setup();

    await flushPromises();

    expect(banOnly.wrapper.findAll('button').some((button) => button.text().includes('Mass ban'))).toBe(false);
    banOnly.wrapper.unmount();

    held.denied.clear();
    const withMassBan = setup();

    await flushPromises();

    expect(withMassBan.wrapper.findAll('button').some((button) => button.text().includes('Mass ban'))).toBe(true);
    withMassBan.wrapper.unmount();
  });

  it('marks each channel a mass ban reaches or skips, and offers a moderator no switch for them', async () => {
    const { wrapper } = setup();

    await flushPromises();
    const trigger = wrapper.find('[data-mass-ban-channels-trigger]');

    expect(trigger.text()).toContain('3 of 5');

    await trigger.trigger('click');
    await flushPromises();

    const rows = wrapper.findAll('[data-mass-ban-channel]');
    const marks = rows.map((row) => [
      row.attributes('data-mass-ban-channel'),
      row.attributes('data-mark'),
    ]);

    expect(marks).toEqual([
      ['mine', 'own'],
      ['live_one', 'asksFirst'],
      ['zoe', 'on'],
      ['never_asked', 'off'],
      ['no_bot', 'notHere'],
    ]);

    expect(rows.some((row) => row.find('button').exists())).toBe(false);

    wrapper.unmount();
  });

  it('takes a whole mass ban back after one confirm, and says per account what the platform refused', async () => {
    massBanBatches = [
      massBanBatch('batch-mine', {}),
      massBanBatch('batch-zoe', { channelLogin: 'zoe' }),
    ];

    http.POST.mockImplementation(async () => {
      massBanBatches = [
        massBanBatch('batch-mine', {
          banned: 0,
          targets: [{
            twitchUserId: '456',
            status: 'free',
            attempts: 1,
            error: 'taken_back',
          }],
        }),
        massBanBatch('batch-zoe', {
          channelLogin: 'zoe',
          banned: 1,
          targets: [{
            twitchUserId: '123',
            status: 'take_back_failed',
            attempts: 1,
            error: 'The moderator lost the permission.',
          }],
        }),
      ];

      const answer = {
        channels: 2,
        lifting: 6,
        stopped: 0,
        kept: 0,
      };

      return { data: { data: answer }, response: ok };
    });

    const { wrapper } = setup();

    await flushPromises();
    await wrapper.find('[data-mass-ban-lists-trigger]').trigger('click');
    await flushPromises();

    // Two channels, one list.
    expect(wrapper.findAll('[data-mass-ban-list]')).toHaveLength(1);

    await wrapper.find('[data-take-back]').trigger('click');
    await flushPromises();

    expect(http.POST).not.toHaveBeenCalled();

    document.querySelector<HTMLButtonElement>('[data-confirm-action]')?.click();
    await flushPromises();

    expect(http.POST).toHaveBeenCalledExactlyOnceWith(
      '/api/v{version}/channels/{channelId}/moderation/actions/mass-ban/batches/{batchId}/revert',
      {
        params: {
          path: {
            version: '1',
            channelId: 'channel',
            batchId: 'batch-mine',
          },
        },
      },
    );

    expect(wrapper.find('[data-mass-ban-list]').attributes('data-state')).toBe('takeBackFailed');

    const refusals = wrapper.findAll('[data-mass-ban-refusal]').map((refusal) => refusal.text());

    expect(refusals).toEqual([
      expect.stringMatching(/Raider in zoe: not lifted.*The moderator lost the permission\./s),
    ]);

    wrapper.unmount();
  });

  it('offers no way back for a list another moderator started, because the bot refuses it', async () => {
    const others = { requestedBy: 'other_mod', startedByYou: false };

    massBanBatches = [massBanBatch('batch-other', others)];

    const { wrapper } = setup();

    await flushPromises();
    await wrapper.find('[data-mass-ban-lists-trigger]').trigger('click');
    await flushPromises();

    expect(wrapper.find('[data-mass-ban-list]').text()).toContain('Only other_mod can take this list back.');
    expect(wrapper.find('[data-take-back]').exists()).toBe(false);

    wrapper.unmount();
  });

  it('hides the spam switch where the bot is installed or the reader holds no role', async () => {
    const { wrapper } = setup();

    await flushPromises();

    expect(wrapper.find('[data-own-name-removal]').exists()).toBe(false);

    wrapper.unmount();
  });

  it('offers the switch for every moderated channel, also where this channel needs no own yes', async () => {
    const { wrapper } = setup();

    await flushPromises();

    expect(wrapper.find('[data-spam-everywhere]').exists()).toBe(true);

    wrapper.unmount();
  });

  it('shows this channel as covered and locked while the switch for every channel is on', async () => {
    removal = { enabled: false, applies: true };
    everywhere = true;

    const { wrapper } = setup();

    await flushPromises();

    const one = wrapper.find('[data-own-name-removal]');

    expect(one.attributes('aria-checked')).toBe('true');
    expect(one.attributes('disabled')).toBeDefined();
    expect(wrapper.text()).toContain('Your switch for every channel already covers this one.');

    wrapper.unmount();
  });

  it('saves the moderator\'s own yes, reads the inbox again and rolls back when the bot refuses', async () => {
    removal = { enabled: false, applies: true };
    http.PUT.mockResolvedValue({ data: { data: { enabled: true, applies: true } }, response: ok });

    const { wrapper, queries } = setup();
    const inbox = ['channels', 'channel', 'action-required'];

    queries.setQueryData(inbox, []);
    await flushPromises();

    expect(wrapper.text()).toContain('Remove spam in my name');
    await wrapper.find('[data-own-name-removal]').trigger('click');
    await flushPromises();

    expect(http.PUT).toHaveBeenCalledWith(
      '/api/v{version}/channels/{channelId}/moderation/spam-defense/own-name-removal',
      expect.objectContaining({ body: { enabled: true } }),
    );

    expect(queries.getQueryData(['channels', 'channel', 'own-name-spam-removal']))
      .toEqual({ enabled: true, applies: true });

    expect(queries.getQueryState(inbox)?.isInvalidated).toBe(true);

    http.PUT.mockResolvedValue({ error: { detail: 'You hold no moderator role on this channel.' }, response: { status: 403, ok: false } });
    vi.mocked(toast.error).mockClear();
    await wrapper.find('[data-own-name-removal]').trigger('click');
    await flushPromises();

    expect(queries.getQueryData(['channels', 'channel', 'own-name-spam-removal']))
      .toEqual({ enabled: true, applies: true });

    await vi.waitFor(() =>
      expect(toast.error).toHaveBeenCalledWith(
        'Not saved: Save spam removal in your name',
        expect.objectContaining({
          description: expect.stringContaining('You hold no moderator role on this channel.'),
        }),
      ),
    );

    expect(toast.error).toHaveBeenCalledTimes(1);

    wrapper.unmount();
  });

  it('says so when the bot is not a moderator in the channel', async () => {
    protection = [
      {
        key: 'bot_moderator',
        state: 'warning',
        platform: 'twitch',
        reason: 'The bot is not a moderator.',
      },
      {
        key: 'eventsub_moderation',
        state: 'ok',
        platform: 'twitch',
        reason: 'Fine.',
      },
    ];

    const { wrapper } = setup();

    await flushPromises();

    const row = wrapper.find('[data-check="bot_moderator"]');

    expect(row.attributes('data-state')).toBe('warning');
    expect(row.text()).toContain('Check: The bot is a moderator');
    expect(row.text()).toContain('The bot is not a moderator.');
    expect(wrapper.find('[data-check="eventsub_moderation"]').text()).not.toContain('Fine.');

    wrapper.unmount();
  });

  it('starts a lockdown, shows its end time, adds time, and ends it again', async () => {
    const { wrapper } = setup();

    await flushPromises();
    await wrapper.find('[data-lockdown-start]').trigger('click');
    await flushPromises();

    expect(http.POST).toHaveBeenCalledWith(
      '/api/v{version}/channels/{channelId}/spam-defense/lockdown',
      expect.objectContaining({ body: expect.objectContaining({ platform: 'twitch', controls: [0, 1, 2, 3] }) }),
    );

    wrapper.unmount();

    lockdown = [{
      id: 'w',
      platform: 'twitch',
      expiresAt: '2099-01-01T12:00:00Z',
      endedAt: null,
      engaged: [0],
    }];

    const again = setup().wrapper;

    await flushPromises();

    expect(again.find('[data-lockdown]').text()).toContain('Lockdown is on until');
    expect(again.find('[data-lockdown-start]').exists()).toBe(false);

    await again.find('[data-lockdown-extend]').trigger('click');
    await flushPromises();

    expect(http.POST).toHaveBeenLastCalledWith(
      '/api/v{version}/channels/{channelId}/spam-defense/lockdown/extend',
      expect.objectContaining({ body: { platform: 'twitch' } }),
    );

    await again.find('[data-lockdown-end]').trigger('click');
    await flushPromises();

    expect(http.POST).toHaveBeenCalledWith(
      '/api/v{version}/channels/{channelId}/spam-defense/lockdown/end',
      expect.objectContaining({ body: { platform: 'twitch' } }),
    );

    again.unmount();
  });
});
