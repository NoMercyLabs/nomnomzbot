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
import { createPinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';
import { createMemoryHistory, createRouter, RouterView, type Router } from 'vue-router';

import { queryPlugin } from '@/__tests__/queryPlugin';
import { postponedGuides } from '@/composables/useBotChoice';
import { i18n } from '@/i18n';
import botAccountWords from '@/views/dashboard/settings/white-label-bot/i18n/en.json';
import setupWords from '@/views/site/setup/i18n/en.json';

import en from '../i18n/en.json';
import BotGuideView from '../BotGuideView.vue';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { ok: boolean; status: number };
};
type Sent = {
  method: string;
  path: string;
  body: unknown;
  channel?: string;
  provider?: string;
};
type SignInWindow = { settled: (outcome: { error: string | null }) => void };

const base = {
  choice: null as string | null,
  ownBotAllowed: true,
  sharedBot: {
    twitchUserId: '900',
    login: 'house_bot',
    pictureUrl: 'https://pic.test/house.png',
  },
  speakingBot: null as {
    twitchUserId: string;
    login: string;
    pictureUrl: string | null;
  } | null,
  isModerator: null as boolean | null,
  ownAccount: {
    twitchUserId: '1',
    login: 'streamer',
    pictureUrl: 'https://pic.test/me.png',
  },
  ownAccountCanChat: true,
};
const ownBot = {
  twitchUserId: '901',
  login: 'my_own_bot',
  pictureUrl: null,
};

const server = vi.hoisted(() => ({
  setup: null as unknown,
  poll: null as unknown,
  scopes: [] as unknown[],
  signInDead: false,
  refuse: {} as Record<string, number>,
  sent: [] as unknown[],
  onSent: undefined as ((path: string) => void) | undefined,
  kick: null as unknown,
  openOn: 'twitch' as 'twitch' | 'kick',
  windows: [] as unknown[],
}));

const ok = (data: unknown): Answer => ({ data: { data }, response: { ok: true, status: 200 } });

function read(path: string, channel?: string): Answer {
  if (path.endsWith('/bot/setup'))
    return ok(channel === 'k1'
      ? server.kick
      : server.setup);

  if (path.endsWith('/missing-scopes'))
    return ok({ connectionStatus: 'connected', scopes: server.scopes });

  if (path.endsWith('/integrations/status'))
    return ok([{
      provider: 'twitch',
      connected: true,
      needsReauth: server.signInDead,
    }]);

  return path.endsWith('/bot/status')
    ? ok({ connected: false, usesSharedBot: true })
    : ok(null);
}

function write(method: string, path: string, init?: Init): Answer {
  server.sent.push({
    method,
    path,
    body: init?.body,
    channel: init?.params?.path.channelId,
    provider: init?.params?.path.provider,
  });

  const refusal = Object.keys(server.refuse).find((end) => path.endsWith(end));

  if (refusal !== undefined) {
    const status = server.refuse[refusal]!;

    return { error: { status }, response: { ok: false, status } };
  }

  server.onSent?.(path);

  if (path.endsWith('/device/poll'))
    return ok(server.poll);

  if (path.endsWith('/connect'))
    return ok({ authorizeUrl: 'https://kick.test/authorize' });

  return ok({
    deviceCode: 'd1',
    userCode: 'ABCD',
    verificationUri: 'https://www.twitch.tv/activate',
    interval: 1,
    expiresIn: 600,
  });
}

type Init = {
  body?: unknown;
  params?: { path: { channelId?: string; provider?: string } };
};

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string, init?: Init) => read(path, init?.params?.path.channelId),
    PUT: async (path: string, init?: Init) => write('PUT', path, init),
    POST: async (path: string, init?: Init) => write('POST', path, init),
  },
}));

vi.mock('@/lib/oauthPopup', () => ({
  openOAuthPopup: (url: string, settled: unknown) => {
    server.windows.push({ url, settled });

    return true;
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => {
    const rows = ['twitch', 'kick'].map((provider) => ({
      kind: 'own',
      provider,
      channelId: provider === 'kick'
        ? 'k1'
        : 'c1',
      displayName: 'Streamer',
      profileImageUrl: null,
      chatColor: '#ff0000',
    }));
    const open = rows.find((row) => row.provider === server.openOn)!;

    return {
      channels: ref(rows),
      channelId: ref(open.channelId),
      current: ref(open),
    };
  },
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: () => true }),
}));

const blank = { template: '<div />' };
let mounted: VueWrapper | null = null;

async function settle(): Promise<void> {
  await flushPromises();
  await flushPromises();
}

async function open(setup: Partial<typeof base> = {}, path = '/guide'): Promise<Router> {
  server.setup = { ...base, ...setup };
  const names = ['dashboard-home', 'dashboard-settings-billing', 'dashboard-settings-white-label-bot'];
  const others = names.map((name) => ({
    name,
    path: `/${name}`,
    component: blank,
  }));
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      ...others,
      {
        name: 'dashboard-bot-guide',
        path: '/guide',
        component: BotGuideView,
      },
    ],
  });

  await router.push(path);

  mounted = mount(RouterView, {
    attachTo: document.body,
    global: { plugins: [i18n, createPinia(), router, queryPlugin()] },
  });

  await settle();

  return router;
}

const text = (): string => document.body.textContent ?? '';
const at = <T extends HTMLElement = HTMLElement>(selector: string): T | null =>
  document.body.querySelector<T>(selector);
const step = (): string | undefined => at('[data-step]')?.dataset.step;
const sent = (end: string): Sent[] =>
  (server.sent as Sent[]).filter((call) => call.path.endsWith(end));

async function press(action: string): Promise<void> {
  at(`[data-action="${action}"]`)!.click();
  await settle();
}

async function pick(choice: string): Promise<void> {
  at(`[data-choice="${choice}"] [role="radio"]`)!.click();
  await settle();
}

beforeEach(() => {
  i18n.global.mergeLocaleMessage('en', en);
  i18n.global.mergeLocaleMessage('en', botAccountWords);
  i18n.global.mergeLocaleMessage('en', setupWords);
  postponedGuides.value = [];
  server.poll = { status: 'pending' };
  server.scopes = [];
  server.signInDead = false;
  server.refuse = {};
  server.sent = [];
  server.onSent = undefined;
  server.openOn = 'twitch';
  server.kick = null;
  server.windows = [];
});

afterEach(() => {
  vi.useRealTimers();
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

describe('Bot guide: who speaks', () => {
  it('shows a chat line with the real name and picture of each account, and picks nothing itself', async () => {
    await open();

    expect(at('[data-choice="shared"]')?.textContent).toContain('house_bot');
    expect(at('[data-choice="shared"] [data-test="picture"]')?.getAttribute('src')).toBe('https://pic.test/house.png');
    expect(at('[data-choice="streamer"] [data-test="name"]')?.textContent).toBe('streamer');
    expect(at('[data-choice="streamer"] [data-test="picture"]')?.getAttribute('src')).toBe('https://pic.test/me.png');
    expect(at<HTMLButtonElement>('[data-action="guide-next"]')?.disabled).toBe(true);
    expect(server.sent).toEqual([]);
  });

  it('says what the shared bot does and how to take it out, then stores the pick', async () => {
    server.onSent = (path) => {
      if (path.endsWith('/bot/choice')) {
        server.setup = {
          ...base,
          choice: 'shared',
          speakingBot: base.sharedBot,
          isModerator: true,
        };
      }
    };

    await open();
    await pick('shared');

    const notice = at('[data-slot="shared-consequences"]')?.textContent;

    expect(notice).toContain('house_bot joins your chat');
    expect(notice).toContain('Do not ban house_bot');
    expect(notice).toContain('Bot account');

    await press('guide-next');

    expect(sent('/bot/choice')[0]?.body).toEqual({ choice: 'shared' });
    expect(step()).toBe('finish');
    expect(text()).toContain('house_bot speaks in your chat');
    expect(text()).toContain('house_bot is a moderator');
    expect(at('[data-action="guide-say-hi"]')).toBeNull();
  });

  it('keeps the own bot in sight without a dead button when the plan has none', async () => {
    await open({ ownBotAllowed: false });

    expect(at<HTMLButtonElement>('[data-choice="own"] [role="radio"]')?.disabled).toBe(true);
    expect(at('[data-choice="own"]')?.textContent).toContain('Your plan does not include an own bot');
    expect(at('[data-choice="own"] a')?.getAttribute('href')).toBe('/dashboard-settings-billing');
  });

  it('says that our bot is away when none is connected', async () => {
    await open({ sharedBot: undefined });

    expect(at<HTMLButtonElement>('[data-choice="shared"] [role="radio"]')?.disabled).toBe(true);
    expect(at('[data-choice="shared"]')?.textContent).toContain('not connected right now');
  });

  it('stays on the step and says so when the pick could not be stored', async () => {
    server.refuse = { '/bot/choice': 500 };
    await open();
    await pick('shared');
    await press('guide-next');

    expect(step()).toBe('who');
    expect(at('[data-tone="error"]')).not.toBeNull();
  });
});

describe('Bot guide: the streamer speaks under their own name', () => {
  it('stores nothing before the streamer confirmed what it means', async () => {
    await open();
    await pick('streamer');
    await press('guide-next');

    expect(step()).toBe('name');
    expect(text()).toContain('Every command answer, timer and alert line appears under your name, as if you typed it.');
    expect(at('[data-test="name"]')?.textContent).toBe('streamer');
    expect(sent('/bot/choice')).toEqual([]);

    server.setup = { ...base, choice: 'streamer' };
    await press('guide-confirm-name');

    expect(sent('/bot/choice')[0]?.body).toEqual({ choice: 'streamer' });
    expect(text()).toContain('streamer speaks in your chat');
    expect(at('[data-slot="bot-moderator"]')).toBeNull();
  });

  it('offers the sign-in instead of the confirm while Twitch does not let the account write', async () => {
    await open({ ownAccountCanChat: false });
    await pick('streamer');
    await press('guide-next');

    expect(at('[data-action="guide-confirm-name"]')).toBeNull();
    expect(at('[data-action="guide-sign-in-again"]')).not.toBeNull();
  });
});

describe('Bot guide: an own bot', () => {
  it('walks from the choice to connected and moderator, and gives the role only on the button', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    await open();
    await pick('own');
    await press('guide-next');

    expect(step()).toBe('connect');
    expect(text()).toContain('Sign in as the bot, not as streamer');
    expect(at('[data-action="guide-signup"]')?.getAttribute('href')).toBe('https://www.twitch.tv/signup');

    await press('guide-sign-in-bot');

    expect(text()).toContain('ABCD');

    server.poll = { status: 'authorized', bot: { connected: true, login: 'my_own_bot' } };

    server.setup = {
      ...base,
      choice: 'own',
      speakingBot: ownBot,
      isModerator: false,
    };

    await vi.advanceTimersByTimeAsync(1100);
    await settle();

    expect(step()).toBe('moderator');
    expect(text()).toContain('/mod my_own_bot');
    expect(sent('/moderation/moderators')).toEqual([]);

    server.setup = {
      ...base,
      choice: 'own',
      speakingBot: ownBot,
      isModerator: true,
    };

    await press('guide-make-moderator');

    expect(sent('/moderation/moderators')[0]?.body).toEqual({ targetTwitchUserId: '901' });
    expect(text()).toContain('my_own_bot is a moderator');

    await press('guide-next');

    expect(step()).toBe('finish');
    expect(text()).toContain('my_own_bot speaks in your chat');
    expect(text()).toContain('/unmod house_bot');
    expect(sent('/bot/hello')).toEqual([]);

    await press('guide-say-hi');

    expect(sent('/bot/hello')).toHaveLength(1);
    expect(text()).toContain('Your bot said hello');
  });

  it.each([
    ['BOT_IS_STREAMER', 'ownAccount'],
    ['SYSTEM_BOT_NOT_ALLOWED', 'sharedBot'],
    ['NOT_ENTITLED', 'plan'],
  ] as const)('names the cause and the next step of the refusal %s', async (errorCode, word) => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    server.poll = { status: 'error', errorCode };
    await open();
    await pick('own');
    await press('guide-next');
    await press('guide-sign-in-bot');
    await vi.advanceTimersByTimeAsync(1100);
    await settle();

    const words = botAccountWords.dashboard.settings.whiteLabelBot.login.refused[word];

    expect(text()).toContain(words.cause);
    expect(text()).toContain(words.next);
    expect(step()).toBe('connect');
  });

  it.each(['expired', 'denied'] as const)('says so when the sign-in is %s', async (status) => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    server.poll = { status };
    await open();
    await pick('own');
    await press('guide-next');
    await press('guide-sign-in-bot');
    await vi.advanceTimersByTimeAsync(1100);
    await settle();

    const words = botAccountWords.dashboard.settings.whiteLabelBot.login[status];

    expect(text()).toContain(words.cause);
    expect(text()).toContain(words.next);
  });

  it('offers the sign-in in place when Twitch refuses the role, and keeps the command', async () => {
    server.refuse = { '/moderation/moderators': 403 };

    await open({
      choice: 'own',
      speakingBot: ownBot,
      isModerator: false,
    });

    await press('guide-make-moderator');

    expect(at('[data-action="guide-sign-in-again"]')).not.toBeNull();
    expect(at('[data-action="guide-make-moderator"]')).toBeNull();
    expect(text()).toContain('/mod my_own_bot');
  });

  it('asks for the permission first when Twitch does not have it yet', async () => {
    server.scopes = [{ scope: 'channel:manage:moderators' }];

    await open({
      choice: 'own',
      speakingBot: ownBot,
      isModerator: false,
    });

    expect(at('[data-action="guide-sign-in-again"]')).not.toBeNull();
    expect(at('[data-action="guide-make-moderator"]')).toBeNull();
  });

  it('says that the bot is signed out, with the way back in', async () => {
    await open({ choice: 'own' });

    expect(text()).toContain('Nobody speaks in your chat right now');

    await press('guide-reconnect');

    expect(step()).toBe('connect');
  });
});

describe('Bot guide: around the steps', () => {
  it('fixes a dead Twitch sign-in before any step', async () => {
    server.signInDead = true;
    await open();

    expect(step()).toBeUndefined();
    expect(text()).toContain('Your Twitch sign-in stopped working');
    expect(at('[data-action="guide-sign-in-again"]')).not.toBeNull();
  });

  it('leaves through "Later" and counts as postponed for this visit', async () => {
    const router = await open();

    await press('guide-later');

    expect(router.currentRoute.value.name).toBe('dashboard-home');
    expect(postponedGuides.value).toEqual(['c1']);
  });

  it('opens at the result when a choice is stored, without "Later", and can start over', async () => {
    await open({
      choice: 'shared',
      speakingBot: base.sharedBot,
      isModerator: true,
    });

    expect(step()).toBe('finish');
    expect(at('[data-action="guide-later"]')).toBeNull();

    await press('guide-again');

    expect(step()).toBe('who');
    expect(at('[data-choice="shared"] [role="radio"]')?.getAttribute('aria-checked')).toBe('true');
  });
});

const kickSetup = {
  ...base,
  sharedBot: undefined,
  ownAccount: {
    twitchUserId: '50',
    login: 'kickstreamer',
    pictureUrl: null,
  },
};
const kickBot = {
  twitchUserId: '51',
  login: 'kick_helper',
  pictureUrl: null,
};

async function openKick(
  setup: Partial<typeof base> = {},
  openOn: 'twitch' | 'kick' = 'kick',
): Promise<void> {
  server.openOn = openOn;
  server.kick = { ...kickSetup, ...setup };

  await open(
    {},
    openOn === 'twitch'
      ? '/guide?on=kick'
      : '/guide',
  );
}

// The sign-in window closed with a yes, and the setup now holds what Kick gave.
async function closeWindow(setup: Partial<typeof base>): Promise<void> {
  server.kick = { ...kickSetup, ...setup };
  (server.windows as SignInWindow[]).at(-1)!.settled({ error: null });
  await settle();
}

describe('Bot guide: who speaks on Kick', () => {
  it('offers the same three choices, each with what viewers see and what it needs', async () => {
    await openKick();

    expect(at('[data-choice="own"]')?.textContent).toContain('You need a second Kick account');
    expect(at('[data-choice="shared"]')?.textContent).toContain('Viewers see the name of our bot');
    expect(at('[data-choice="shared"] [data-test="name"]')?.textContent).toBe('NomNomz');
    expect(at('[data-choice="streamer"]')?.textContent).toContain('under your own name');
    expect(at<HTMLButtonElement>('[data-choice="shared"] [role="radio"]')?.disabled).toBe(false);

    await pick('shared');

    expect(at('[data-slot="shared-consequences"]')).toBeNull();
  });

  it('stores the pick on the Kick channel from the Twitch channel, with no moderator', async () => {
    server.onSent = (path) => {
      if (path.endsWith('/bot/choice')) {
        server.kick = { ...kickSetup, choice: 'shared' };
      }
    };

    await openKick({}, 'twitch');
    await pick('shared');
    await press('guide-next');

    expect(sent('/bot/choice')[0]?.channel).toBe('k1');
    expect(text()).toContain('NomNomz speaks in your Kick chat');
    expect(at('[data-slot="bot-moderator"]')).toBeNull();
    expect(text()).not.toContain('/mod');
  });

  it('signs the own bot in with Kick and goes straight to the result', async () => {
    await openKick();
    await pick('own');
    await press('guide-next');

    expect(at('[data-action="guide-signup"]')?.getAttribute('href')).toBe('https://kick.com');
    expect(text()).toContain('Sign out on kick.com first');

    await press('guide-sign-in-bot');

    expect(sent('/connect')[0]?.provider).toBe('kick_bot');
    expect(sent('/connect')[0]?.body).toMatchObject({ scopeSetKey: 'kick_bot.chat' });

    await closeWindow({ choice: 'own', speakingBot: kickBot });

    expect(step()).toBe('finish');
    expect(text()).toContain('kick_helper speaks in your Kick chat');
    expect(at('[data-action="guide-say-hi"]')).not.toBeNull();
    expect(at('[data-slot="bot-moderator"]')).toBeNull();
  });

  it('stays and says so when the sign-in gave the streamer their own account', async () => {
    await openKick();
    await pick('own');
    await press('guide-next');
    await press('guide-sign-in-bot');
    await closeWindow({ choice: 'own', speakingBot: kickSetup.ownAccount });

    expect(step()).toBe('connect');
    expect(at('[data-slot="kick-own-account"]')?.textContent).toContain('your own account');
  });

  it('asks to connect Kick again before any step while the sign-in may not write', async () => {
    await openKick({ ownAccountCanChat: false });

    expect(step()).toBeUndefined();
    expect(at('[data-action="guide-sign-in-again"]')?.textContent).toContain('Connect Kick again');

    await press('guide-sign-in-again');

    expect(sent('/connect')[0]?.provider).toBe('kick');
    expect(sent('/connect')[0]?.body).toMatchObject({ scopeSetKey: 'kick.chat' });
  });

  it('shows no away row for our bot on Kick, only the sign-in that is missing', async () => {
    await openKick({ choice: 'shared', ownAccountCanChat: false });

    expect(text()).toContain('Nobody speaks in your Kick chat right now');
    expect(at('[data-slot="bot-away"]')).toBeNull();
    expect(at('[data-slot="streamer-sign-in"]')?.textContent).toContain('Kick');
  });

  it('says that the own Kick bot is signed out before another voice counts', async () => {
    await openKick({ choice: 'own', speakingBot: kickBot });
    await press('guide-again');
    await pick('shared');
    await press('guide-next');

    expect(text()).toContain('Sign out kick_helper?');
    expect(sent('/bot/choice')).toEqual([]);

    at('[data-confirm-action]')!.click();
    await settle();

    expect(sent('/bot/choice')[0]?.body).toEqual({ choice: 'shared' });
  });
});
