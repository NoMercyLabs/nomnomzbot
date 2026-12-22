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

// Stoney 2026-12-22: "shield mode should be way more agressive and basically turn the chat red loud and proud".
// The chat page with shield mode or the bot's lockdown on: a red bar, a red frame, no way to hide it.
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent, h, ref } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import { TooltipProvider } from '@/components/ui/tooltip';
import { i18n } from '@/i18n';
import appWords from '@/i18n/locales/en.json';
import { merge } from '@/lib/array';
import { channelHandlers } from '@/realtime/channels';
import type { HubEventHandler } from '@/realtime/hubEvent';
import { liveHandlers } from '@/realtime/liveSync';
import type { ChannelEventPayload } from '@/realtime/payloads';

import { chatDisplayDefaults } from '../chatDisplay';
import ChatView from '../ChatView.vue';
import en from '../i18n/en.json';

type Call = {
  method: string;
  path: string;
  body: unknown;
};
type Options = { body?: unknown };
type Answer = {
  data?: { data: unknown };
  error?: unknown;
  response: { status: number; ok: boolean };
};

const state = vi.hoisted(() => ({
  shieldOn: false,
  windows: [] as {
    platform: string;
    startedAt: string;
    endedAt: null;
  }[],
  held: new Set<string>(),
  startRefusal: null as {
    title: string;
    detail: string;
    status: number;
  } | null,
  calls: [] as {
    method: string;
    path: string;
    body: unknown;
  }[],
}));

const ok = { status: 200, ok: true } as const;

function bodyFor(path: string): unknown {
  if (path.endsWith('/moderation/shield'))
    return { enabled: state.shieldOn };

  if (path.endsWith('/spam-defense/lockdown'))
    return state.windows;

  return [];
}

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string): Promise<Answer> => {
      state.calls.push({
        method: 'GET',
        path,
        body: undefined,
      });

      return { data: { data: bodyFor(path) }, response: ok };
    },
    PATCH: async (path: string, options?: Options): Promise<Answer> => {
      state.calls.push({
        method: 'PATCH',
        path,
        body: options?.body,
      });

      return { data: { data: null }, response: ok };
    },
    POST: async (path: string, options?: Options): Promise<Answer> => {
      state.calls.push({
        method: 'POST',
        path,
        body: options?.body,
      });

      const refusal = state.startRefusal;

      if (refusal !== null && path.endsWith('/spam-defense/lockdown'))
        return { error: refusal, response: { status: refusal.status, ok: false } };

      return { data: { data: null }, response: ok };
    },
  },
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: { value: true },
    can: (key: string): boolean => state.held.has(key),
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({
    channelId: ref('c1'),
    current: ref({
      login: 'stoney_eagle',
      displayName: 'Stoney_Eagle',
      isLive: true,
    }),
  }),
}));

const moderatorKeys = [
  'chat:read',
  'moderation:chat:settings:read',
  'moderation:shieldmode:read',
  'moderation:shieldmode:write',
  'spam:lockdown:read',
  'spam:lockdown:manage',
];

const shieldPath = '/api/v{version}/channels/{channelId}/moderation/shield';
const lockdownEndPath = '/api/v{version}/channels/{channelId}/spam-defense/lockdown/end';
const lockdownWindow = {
  platform: 'twitch',
  startedAt: '2026-12-22T19:58:00Z',
  endedAt: null,
};

let mounted: VueWrapper | null = null;
let queries = new QueryClient();

async function settle(): Promise<void> {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
}

async function open(viewerChat = false, path = '/app/chat'): Promise<void> {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/app/chat',
        name: 'dashboard-chat',
        component: { template: '<div />' },
        meta: { viewerChat },
      },
      {
        path: '/popout/chat',
        name: 'popout-chat',
        component: { template: '<div />' },
        meta: { popout: true },
      },
    ],
  });

  await router.push(path);
  queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  const framed = defineComponent(() => () => h(TooltipProvider, () =>
    h(ChatView)));

  mounted = mount(framed, {
    attachTo: document.body,
    global: { plugins: [i18n, createPinia(), router, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await settle();
}

async function hubSends(type: string, data: ChannelEventPayload['data']): Promise<void> {
  const event = {
    type,
    broadcasterId: 'c1',
    userId: null,
    userDisplayName: null,
    data,
    timestamp: '2026-12-22T20:00:00Z',
  } as const satisfies ChannelEventPayload;
  const hubHandlers = merge(channelHandlers, liveHandlers).filter(
    (handler): handler is HubEventHandler<ChannelEventPayload> =>
      handler.event === 'ChannelEvent',
  );

  for (const handler of hubHandlers) {
    handler.handle({ queries, channelId: 'c1' }, event);
  }

  await settle();
}

const alarm = (): HTMLElement | null =>
  document.body.querySelector<HTMLElement>('[data-chat-alarm]');
const alertText = (): string =>
  document.body.querySelector('[data-chat-alarm] [role="alert"]')?.textContent?.trim() ?? '';
const frameClasses = (): string[] =>
  [...(document.body.querySelector('[data-slot="panel-card"]')?.classList ?? [])];
const turnOff = (): HTMLElement | null =>
  document.body.querySelector<HTMLElement>('[data-alarm-turn-off]');
const callsTo = (method: string, path: string): Call[] =>
  state.calls.filter((call) =>
    call.method === method && call.path === path);

const panicButton = (): HTMLElement | null =>
  document.body.querySelector<HTMLElement>('[data-chat-panic]');
const lockdownStartPath = '/api/v{version}/channels/{channelId}/spam-defense/lockdown';

beforeEach(() => {
  state.startRefusal = null;
  state.shieldOn = false;
  state.windows = [];
  state.held = new Set(moderatorKeys);
  state.calls.length = 0;
  localStorage.clear();
  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);
  i18n.global.mergeLocaleMessage('en', appWords);

  vi.stubGlobal(
    'ResizeObserver',
    class {
      observe(): void {}
      unobserve(): void {}
      disconnect(): void {}
    },
  );

  HTMLElement.prototype.scrollTo = function (): void {} as typeof HTMLElement.prototype.scrollTo;
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  vi.unstubAllGlobals();
});

describe('the chat alarm', () => {
  it('shows no alarm and no red frame while shield mode is off', async () => {
    await open();

    expect(alarm()).toBeNull();
    expect(frameClasses()).not.toContain('outline-destructive');
  });

  it('turns the chat red with shield mode on at load, and the strip shows no shield entry', async () => {
    state.shieldOn = true;

    await open();

    expect(alertText()).toBe('Shield mode is on');
    expect(frameClasses()).toContain('outline-destructive');
    expect(document.body.querySelector('[data-status-strip]')).toBeNull();
  });

  it('goes on and off with the live events and names who turned it on', async () => {
    await open();

    state.shieldOn = true;

    await hubSends('shield_mode_begin', {
      moderatorId: 'm1',
      moderatorDisplayName: 'Kitte',
      startedAt: new Date().toISOString(),
    });

    expect(alarm()?.querySelector('[data-alarm-detail]')?.textContent).toContain('by Kitte');

    state.shieldOn = false;

    await hubSends('shield_mode_end', {
      moderatorId: 'm1',
      moderatorDisplayName: 'Kitte',
      endedAt: new Date().toISOString(),
    });

    expect(alarm()).toBeNull();
  });

  it('turns shield mode off through one call', async () => {
    state.shieldOn = true;

    await open();
    turnOff()?.click();
    await settle();

    expect(callsTo('PATCH', shieldPath)).toEqual([
      {
        method: 'PATCH',
        path: shieldPath,
        body: { enabled: false },
      },
    ]);
  });

  it('offers no Turn off without the write permission', async () => {
    state.shieldOn = true;
    state.held.delete('moderation:shieldmode:write');

    await open();

    expect(alertText()).toBe('Shield mode is on');
    expect(turnOff()).toBeNull();
  });

  it('cannot be hidden: no close control, and the strip setting off or every kind hidden keeps it', async () => {
    state.shieldOn = true;

    localStorage.setItem('nnz.chat.display', JSON.stringify({
      ...chatDisplayDefaults,
      statusStrip: false,
      statusHidden: ['adRunning', 'adComing', 'pollEnding', 'predictionLocking', 'shieldOn'],
    }));

    await open();

    const controls = [...(alarm()?.querySelectorAll('button') ?? [])].map((button) =>
      button.dataset.alarmTurnOff !== undefined);

    expect(controls).toEqual([true]);
  });

  it('shows the bot lockdown alone with its own text and ends it through the lockdown call', async () => {
    state.windows = [lockdownWindow];

    await open();
    turnOff()?.click();
    await settle();

    expect(alertText()).toBe('Lockdown is on');

    expect(callsTo('POST', lockdownEndPath).map((call) =>
      call.body)).toEqual([{ platform: 'twitch' }]);
  });

  it('names both in one bar when shield mode and lockdown are on', async () => {
    state.shieldOn = true;
    state.windows = [lockdownWindow];

    await open();

    expect(document.body.querySelectorAll('[data-chat-alarm]')).toHaveLength(1);
    expect(alertText()).toBe('Shield mode and lockdown are on');
  });

  it('shows the lockdown the moment the bot pushes it', async () => {
    await open();

    state.windows = [lockdownWindow];
    await hubSends('lockdown_engaged', { platform: 'twitch' });

    expect(alertText()).toBe('Lockdown is on');
  });

  it('never shows in the viewer chat and never reads the shield state there', async () => {
    state.shieldOn = true;

    await open(true);

    expect(alarm()).toBeNull();
    expect(callsTo('GET', shieldPath)).toEqual([]);
  });
});

// Stoney 2026-12-22: "i also need the panic button in the chat header".
describe('the panic button', () => {
  it('starts the lockdown with one press, and the alarm bar takes its place', async () => {
    await open();

    expect(document.body.querySelector('[data-chat-controls] [data-chat-panic]')).not.toBeNull();

    state.windows = [lockdownWindow];
    panicButton()?.click();
    await settle();

    expect(callsTo('POST', lockdownStartPath).map((call) =>
      (call.body as { platform: string }).platform)).toEqual(['twitch']);

    expect(alertText()).toBe('Lockdown is on');
    expect(panicButton()).toBeNull();
  });

  it('is absent without the lockdown manage permission', async () => {
    state.held.delete('spam:lockdown:manage');

    await open();

    expect(panicButton()).toBeNull();
  });

  it('is absent while shield mode is on', async () => {
    state.shieldOn = true;

    await open();

    expect(panicButton()).toBeNull();
  });

  it('sits in the dock header bar, not inside its more menu', async () => {
    await open(false, '/popout/chat');

    const button = document.body.querySelector('[data-dock-header] [data-chat-panic]');

    expect(button).not.toBeNull();
    expect(button?.closest('[role="menu"]')).toBeNull();
    expect(button?.parentElement?.contains(document.body.querySelector('[data-dock-more]'))).toBe(true);
  });

  it('says in the header notice why the lockdown did not start', async () => {
    state.startRefusal = {
      title: 'Conflict',
      detail: 'Spam defense is off for this channel.',
      status: 409,
    };

    await open();
    panicButton()?.click();
    await settle();

    const notice = document.body.querySelector('[data-panic-failed]')?.textContent ?? '';

    expect(notice).toContain('The lockdown did not start:');
    expect(notice).toContain('Spam defense is off for this channel.');
    expect(panicButton()).not.toBeNull();
  });

  it('never shows in the viewer chat', async () => {
    await open(true);

    expect(panicButton()).toBeNull();
  });
});
