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
import { createPinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { computed, h } from 'vue';
import { createMemoryHistory, createRouter, RouterView } from 'vue-router';

import { laptopWidth, setWidth } from '@/__tests__/viewport';
import { i18n } from '@/i18n';

import AdSchedulerView from '../AdSchedulerView.vue';
import en from '../i18n/en.json';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { ok: boolean; status: number };
};

const http = vi.hoisted(() => ({
  GET: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
  PUT: vi.fn<(path: string, init: { body: Record<string, unknown> }) => Promise<Answer>>(),
  use: (): undefined => undefined,
}));

const access = vi.hoisted(() => ({ manage: true }));

vi.mock('@/api/client', () => ({ client: http }));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: computed(() => 'c1') }),
}));

vi.mock('@/composables/useCan', () => ({
  useCan: () => ({ can: (): boolean => access.manage }),
}));

vi.mock('vue-sonner', () => ({
  toast: { success: vi.fn<() => void>(), error: vi.fn<() => void>() },
}));

const settings = {
  mode: 'DelayOnly',
  fullModeOptIn: false,
  busyMessagesPerMinute: 30,
  quietMessagesPerMinute: 4,
  holdOffMinutes: 10,
  maxSnoozesPerStream: 3,
  targetAdsPerHour: 0,
  holdOffOnRaid: true,
  holdOffOnHypeTrain: true,
  holdOffOnSubBurst: true,
  holdOffOnGoal: false,
} as const satisfies Record<string, unknown>;

const status = {
  settings,
  signal: {
    messagesPerMinute: 42.25,
    uniqueChatters: 17,
    baselineMessagesPerMinute: 12,
  },
  nextAdAt: null,
  lastDecision: 'snoozed',
  lastDecisionReason: 'busy_chat:42',
  lastError: null,
  errorBlocked: false,
  platforms: [
    { platform: 'Twitch', supported: true },
    { platform: 'Kick', supported: false },
  ],
} as const satisfies Record<string, unknown>;

let wrapper: VueWrapper | undefined;

async function open(): Promise<VueWrapper> {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  wrapper = mount(AdSchedulerView, {
    global: { plugins: [i18n, createPinia(), [VueQueryPlugin, { queryClient: queries }]] },
  });

  await flushPromises();

  return wrapper;
}

beforeEach(() => {
  i18n.global.mergeLocaleMessage('en', en);
  access.manage = true;
  setWidth(laptopWidth);

  http.GET.mockImplementation(async () => ({
    data: { data: status },
    response: { ok: true, status: 200 },
  }));

  http.PUT.mockImplementation(async () => ({ data: {}, response: { ok: true, status: 200 } }));
});

afterEach(() => {
  wrapper?.unmount();
  vi.clearAllMocks();
});

describe('AdSchedulerView', () => {
  it('shows the live chat rate, the last decision and the unsupported platform', async () => {
    const page = await open();

    expect(page.get('[data-signal-rate]').text()).toContain('42.3');
    expect(page.get('[data-signal-rate]').text()).toContain('12.0');

    expect(page.get('[data-last-decision]').text()).toBe(
      'The bot delayed the next ad. Chat was busy: 42 messages per minute.',
    );

    expect(page.get('[data-platforms]').text()).toContain('Not supported on Kick');
    expect(page.get('[data-platforms]').text()).toContain('Twitch: ad control available');
  });

  it('asks before a route change drops a changed policy', async () => {
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [
        { path: '/ads', component: AdSchedulerView },
        { path: '/other', component: { render: () => null } },
      ],
    });

    await router.push('/ads');

    const queryClient = new QueryClient();

    wrapper = mount({ render: () => h(RouterView) }, {
      attachTo: document.body,
      global: { plugins: [i18n, createPinia(), router, [VueQueryPlugin, { queryClient }]] },
    });

    await flushPromises();
    await wrapper.get('#ad-holdOffMinutes').setValue(25);

    const leaving = router.push('/other');

    await flushPromises();
    expect(router.currentRoute.value.path).toBe('/ads');

    document.querySelector<HTMLButtonElement>('[data-unsaved-stay]')!.click();
    await leaving;

    expect(router.currentRoute.value.path).toBe('/ads');
    expect((wrapper.get('#ad-holdOffMinutes').element as HTMLInputElement).value).toBe('25');
  });

  it('keeps Save off until the policy changes, then sends the whole policy', async () => {
    const page = await open();

    expect(page.get('[data-editor-save]').attributes('disabled')).toBeDefined();

    await page.get('#ad-busyMessagesPerMinute').setValue('45');
    await page.get('[data-editor-save]').trigger('click');
    await flushPromises();

    expect(http.PUT).toHaveBeenCalledWith(
      '/api/v{version}/channels/{channelId}/ad-scheduler',
      expect.objectContaining({ body: { ...settings, busyMessagesPerMinute: 45 } }),
    );
  });

  it('sends the ads-per-hour target with the policy', async () => {
    const page = await open();

    await page.get('#ad-targetAdsPerHour').setValue('3');
    await page.get('[data-editor-save]').trigger('click');
    await flushPromises();

    expect(http.PUT).toHaveBeenCalledWith(
      '/api/v{version}/channels/{channelId}/ad-scheduler',
      expect.objectContaining({ body: { ...settings, targetAdsPerHour: 3 } }),
    );
  });

  it('blocks Save in Full mode until the streamer ticks the opt-in', async () => {
    const page = await open();

    await page.get('#ad-mode-Full').trigger('click');
    await flushPromises();

    expect(page.text()).toContain(en.dashboard.settings.adScheduler.mode.optInRequired);
    expect(page.get('[data-editor-save]').attributes('disabled')).toBeDefined();
    expect(http.PUT).not.toHaveBeenCalled();
  });

  it('hides Save from someone who may not manage the policy', async () => {
    access.manage = false;

    const page = await open();

    expect(page.find('[data-editor-save]').exists()).toBe(false);
    expect(page.get('#ad-busyMessagesPerMinute').attributes('disabled')).toBeDefined();
  });

  it('shows the Twitch refusal and that the bot stopped trying', async () => {
    http.GET.mockImplementation(async () => ({
      data: { data: {
        ...status,
        lastError: 'missing_scope',
        errorBlocked: true,
      } },
      response: { ok: true, status: 200 },
    }));

    const page = await open();

    expect(page.get('[data-last-error]').text()).toContain('Reconnect Twitch on the Integrations page');
    expect(page.get('[data-last-error]').text()).not.toContain('missing_scope');
    expect(page.get('[data-last-error]').text()).toContain('stopped trying');
  });

  async function openWith(extra: Record<string, unknown>): Promise<VueWrapper> {
    http.GET.mockImplementation(async () => ({
      data: { data: { ...status, ...extra } },
      response: { ok: true, status: 200 },
    }));

    return open();
  }

  it('words a hold-off reason code as a sentence', async () => {
    const page = await openWith({
      lastDecision: 'held_off',
      lastDecisionReason: 'hold_off_raid:5',
    });
    const text = page.get('[data-last-decision]').text();

    expect(text).toContain('A raid came in 5 minutes ago.');
    expect(text).not.toContain('hold_off');
  });

  it('says that Twitch has no snooze left', async () => {
    const page = await openWith({
      lastDecision: 'no_snooze_left',
      lastDecisionReason: 'busy_chat:30',
    });
    const text = page.get('[data-last-decision]').text();

    expect(text).toContain('Twitch has no snooze left');
    expect(text).not.toContain('no_snooze_left');
  });

  it('names every platform that reports gifts in the gift setting', () => {
    const label = en.dashboard.settings.adScheduler.holdOff.holdOffOnSubBurst;

    expect(label).toBe('A burst of gifted Twitch or Kick subs, or YouTube memberships');
  });

  it('sends the saved policy again on Try again after the bot stopped', async () => {
    const page = await openWith({ lastError: 'missing_scope', errorBlocked: true });

    await page.get('[data-notice-retry]').trigger('click');
    await flushPromises();

    expect(http.PUT).toHaveBeenCalledExactlyOnceWith(
      '/api/v{version}/channels/{channelId}/ad-scheduler',
      expect.objectContaining({ body: settings }),
    );
  });

  it('offers no Try again while the bot still retries by itself', async () => {
    const page = await openWith({ lastError: 'missing_scope', errorBlocked: false });

    expect(page.find('[data-notice-retry]').exists()).toBe(false);
  });

  it('offers no Try again to someone who may not manage the policy', async () => {
    access.manage = false;

    const page = await openWith({ lastError: 'missing_scope', errorBlocked: true });

    expect(page.find('[data-notice-retry]').exists()).toBe(false);
  });

  it('keeps the normal page margin on a phone', async () => {
    const page = await open();

    expect(page.find('[data-page-body]').exists()).toBe(false);
  });
});
