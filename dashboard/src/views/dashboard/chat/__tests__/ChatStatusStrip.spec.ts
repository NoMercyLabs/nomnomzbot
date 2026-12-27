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
import { nextTick } from 'vue';
import { createI18n } from 'vue-i18n';

import type { OutgoingRaid } from '@/api/raids';
import { adScheduleKey } from '@/api/stream';
import globalEn from '@/i18n/locales/en.json';
import { adBreakBegan } from '@/realtime/adBreak';
import { dashboardHubStatus } from '@/realtime/hubStatus';

import { chatDisplayDefaults, type ChatDisplay } from '../chatDisplay';
import ChatStatusStrip from '../components/ChatStatusStrip.vue';
import en from '../i18n/en.json';
import { switchableKinds } from '../statusStrip';

type Reply = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};

const http = vi.hoisted(() => ({
  GET: vi.fn<(path: string) => Promise<Reply>>(),
  POST: vi.fn<(path: string) => Promise<Reply>>(),
  DELETE: vi.fn<(path: string) => Promise<Reply>>(),
}));
const held = vi.hoisted(() => ({ denied: new Set<string>() }));

vi.mock('@/api/client', () => ({ client: http }));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ can: (key: string) => !held.denied.has(key) }),
}));

const ok = { status: 200, ok: true } as const;
const start = Date.parse('2026-12-22T20:00:00Z');
const startSeconds = start / 1000;
const threeMinutes = 180;

let schedule = {
  snoozeCount: 1,
  snoozeRefreshAt: 0,
  nextAdAt: 0,
  duration: 90,
  lastAdAt: 0,
  prerollFreeTime: 0,
};
let shieldOn = false;
let outgoingRaid: OutgoingRaid | null = null;

function raidAt(startedAt: number): OutgoingRaid {
  return {
    status: 'started',
    toUserId: '100000013',
    toDisplayName: 'FriendlyFox',
    toAvatarUrl: null,
    viewerCount: 18,
    startedAt: new Date(startedAt).toISOString(),
    leavesAt: new Date(startedAt + 90_000).toISOString(),
    showUntil: new Date(startedAt + 116_000).toISOString(),
  };
}

function answerFor(path: string): unknown {
  if (path.endsWith('live-ops/raids'))
    return outgoingRaid;

  if (path.includes('ads/schedule'))
    return schedule;

  if (path.includes('moderation/shield'))
    return { enabled: shieldOn };

  return [];
}

let queries = new QueryClient();
let mounted: VueWrapper | null = null;

function setup(display: Partial<ChatDisplay> = {}): VueWrapper {
  queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const pinia = createPinia();

  setActivePinia(pinia);

  mounted = mount(ChatStatusStrip, {
    attachTo: document.body,
    props: {
      channelId: 'channel',
      display: { ...chatDisplayDefaults, ...display },
    },
    global: {
      plugins: [pinia, [VueQueryPlugin, { queryClient: queries }], createI18n({
        legacy: false,
        locale: 'en',
        messages: { en: { ...en, common: { countdown: globalEn.common.countdown } } },
      })],
    },
  });

  return mounted;
}

async function tick(milliseconds: number): Promise<void> {
  vi.advanceTimersByTime(milliseconds);
  await flushPromises();
}

function stripOf(wrapper: VueWrapper) {
  return wrapper.find('[data-status-strip]');
}

function adBreakAt(startedAt: number, durationSeconds: number) {
  return {
    type: 'ad_break_begin',
    broadcasterId: 'channel',
    userId: null,
    userDisplayName: null,
    data: {
      durationSeconds,
      isAutomatic: true,
      startedAt: new Date(startedAt).toISOString(),
      requesterUserId: null,
      requesterDisplayName: null,
    },
    timestamp: new Date(startedAt).toISOString(),
  };
}

beforeEach(() => {
  vi.useFakeTimers({
    toFake: ['Date', 'setInterval', 'clearInterval', 'setTimeout', 'clearTimeout'],
  });

  vi.setSystemTime(start);

  schedule = {
    ...schedule,
    snoozeCount: 1,
    nextAdAt: 0,
  };

  shieldOn = false;
  outgoingRaid = null;
  http.DELETE.mockReset();
  http.DELETE.mockResolvedValue({ response: ok });
  held.denied.clear();
  dashboardHubStatus.value = 'connected';
  http.GET.mockReset();
  http.POST.mockReset();
  http.GET.mockImplementation(async (path) => ({ data: { data: answerFor(path) }, response: ok }));
  http.POST.mockResolvedValue({ response: ok });
});

afterEach(() => {
  vi.useRealTimers();
  mounted?.unmount();
  mounted = null;
});

describe('ChatStatusStrip', () => {
  it('renders nothing while no state is active', async () => {
    const wrapper = setup();

    await flushPromises();

    expect(stripOf(wrapper).exists()).toBe(false);
  });

  it('counts down to the next ad, then shows the running ad, then goes away', async () => {
    schedule = { ...schedule, nextAdAt: startSeconds + threeMinutes };
    const wrapper = setup();

    await flushPromises();

    expect(stripOf(wrapper).attributes('data-kind')).toBe('adComing');
    expect(wrapper.find('[data-status-clock]').text()).toBe('3:00');

    await tick(10_000);

    expect(wrapper.find('[data-status-clock]').text()).toBe('2:50');

    await tick(170_000);
    schedule = { ...schedule, nextAdAt: startSeconds + 3600 };
    const adBreak = adBreakAt(Date.now(), 90);

    adBreakBegan.handle({ queries, channelId: 'channel' }, adBreak);
    await flushPromises();

    expect(stripOf(wrapper).attributes('data-kind')).toBe('adRunning');
    expect(wrapper.find('[data-status-clock]').text()).toBe('1:30');

    await tick(90_000);

    expect(stripOf(wrapper).exists()).toBe(false);
  });

  it('snoozes the ad once through the snooze call and drops Snooze when none is left', async () => {
    schedule = { ...schedule, nextAdAt: startSeconds + threeMinutes };
    const wrapper = setup();

    await flushPromises();

    schedule = {
      ...schedule,
      snoozeCount: 0,
      nextAdAt: startSeconds + threeMinutes + 300,
    };

    await wrapper.find('[data-status-action]').trigger('click');
    await flushPromises();

    expect(http.POST).toHaveBeenCalledTimes(1);
    expect(http.POST.mock.calls[0]?.[0]).toBe('/api/v{version}/channels/{channelId}/live-ops/ads/snooze');
    expect(wrapper.find('[data-status-action]').exists()).toBe(false);
  });

  it('offers no Snooze when no snooze is left', async () => {
    schedule = {
      ...schedule,
      snoozeCount: 0,
      nextAdAt: startSeconds + threeMinutes,
    };

    const wrapper = setup();

    await flushPromises();

    expect(wrapper.find('[data-status-action]').exists()).toBe(false);
  });

  it('offers no Snooze to a person who may not snooze', async () => {
    held.denied.add('live-ops:ads:write');
    schedule = { ...schedule, nextAdAt: startSeconds + threeMinutes };
    const wrapper = setup();

    await flushPromises();

    expect(stripOf(wrapper).attributes('data-kind')).toBe('adComing');
    expect(wrapper.find('[data-status-action]').exists()).toBe(false);
  });

  it('shows the most important state and lists the other behind +1', async () => {
    schedule = { ...schedule, nextAdAt: startSeconds + threeMinutes };
    const wrapper = setup();

    await flushPromises();
    dashboardHubStatus.value = 'reconnecting';
    await nextTick();
    await tick(5_000);

    expect(stripOf(wrapper).attributes('data-kind')).toBe('connectionLost');
    expect(wrapper.find('[data-status-more]').text()).toBe('+1');

    await wrapper.find('[data-status-more]').trigger('click');
    await flushPromises();
    const rest = [...document.querySelectorAll('[data-status-rest] li')].map((row) =>
      row.getAttribute('data-kind'));

    expect(rest).toEqual(['adComing']);
  });

  it('keeps a closed state hidden for this event and shows the next event', async () => {
    schedule = { ...schedule, nextAdAt: startSeconds + threeMinutes };
    const wrapper = setup();

    await flushPromises();
    await wrapper.find('[data-status-close]').trigger('click');

    expect(stripOf(wrapper).exists()).toBe(false);

    queries.setQueryData(adScheduleKey('channel'), { ...schedule, nextAdAt: startSeconds + threeMinutes + 60 });
    await nextTick();

    expect(stripOf(wrapper).attributes('data-kind')).toBe('adComing');
  });

  // Shield mode left the strip for the chat alarm (WP-CHT-11): no entry, and no box to switch it off.
  it('has no shield mode entry while shield mode is on', async () => {
    shieldOn = true;
    const wrapper = setup();

    await flushPromises();

    expect(stripOf(wrapper).exists()).toBe(false);
    expect(switchableKinds).toEqual([
      'raidOut',
      'adRunning',
      'adComing',
      'pollEnding',
      'predictionLocking',
    ]);
  });

  it('shows a raid that was already going out, counts down, and never goes below zero', async () => {
    outgoingRaid = raidAt(start - 30_000);
    schedule = { ...schedule, nextAdAt: startSeconds + threeMinutes };
    const wrapper = setup();

    await flushPromises();

    expect(stripOf(wrapper).attributes('data-kind')).toBe('raidOut');
    expect(wrapper.find('[data-status-text]').text()).toBe('Raid to FriendlyFox with 18 viewers leaves in');
    expect(wrapper.find('[data-status-clock]').text()).toBe('1:00');

    await tick(61_000);

    expect(wrapper.find('[data-status-clock]').exists()).toBe(false);
    expect(wrapper.find('[data-status-text]').text()).toBe('Raid to FriendlyFox with 18 viewers, leaving any moment');
  });

  it('cancels the raid, says so for a moment, and goes away', async () => {
    outgoingRaid = raidAt(start);
    const wrapper = setup();

    await flushPromises();
    outgoingRaid = {
      ...outgoingRaid,
      status: 'cancelled',
      showUntil: new Date(start + 10_000).toISOString(),
    };

    await wrapper.find('[data-status-action]').trigger('click');
    await flushPromises();

    expect(http.DELETE.mock.calls.map(([path]) =>
      path)).toEqual(['/api/v{version}/channels/{channelId}/live-ops/raids']);

    expect(wrapper.find('[data-status-text]').text()).toBe('Raid to FriendlyFox canceled');
    expect(wrapper.find('[data-status-action]').exists()).toBe(false);

    await tick(10_000);

    expect(stripOf(wrapper).exists()).toBe(false);
  });

  it('offers no Cancel to a person who may not raid', async () => {
    held.denied.add('live-ops:raids:write');
    outgoingRaid = raidAt(start);
    const wrapper = setup();

    await flushPromises();

    expect(stripOf(wrapper).attributes('data-kind')).toBe('raidOut');
    expect(wrapper.find('[data-status-action]').exists()).toBe(false);
  });

  it('says nothing about a drop that repairs itself quickly', async () => {
    const wrapper = setup();

    await flushPromises();
    dashboardHubStatus.value = 'reconnecting';
    await nextTick();
    await tick(4_900);

    expect(stripOf(wrapper).exists()).toBe(false);

    dashboardHubStatus.value = 'connected';
    await nextTick();
    await tick(10_000);

    expect(stripOf(wrapper).exists()).toBe(false);
  });

  it('does not count the time the page was out of sight', async () => {
    const visible = vi.spyOn(document, 'visibilityState', 'get').mockReturnValue('hidden');

    document.dispatchEvent(new Event('visibilitychange'));
    const wrapper = setup();

    await flushPromises();
    dashboardHubStatus.value = 'reconnecting';
    await nextTick();
    await tick(60_000);
    visible.mockRestore();
    document.dispatchEvent(new Event('visibilitychange'));
    await nextTick();
    await tick(4_900);

    expect(stripOf(wrapper).exists()).toBe(false);

    await tick(100);

    expect(stripOf(wrapper).attributes('data-kind')).toBe('connectionLost');
  });

  it('never offers to close a lost connection', async () => {
    const wrapper = setup();

    await flushPromises();
    dashboardHubStatus.value = 'reconnecting';
    await nextTick();
    await tick(5_000);

    expect(stripOf(wrapper).attributes('data-kind')).toBe('connectionLost');
    expect(wrapper.find('[data-status-close]').exists()).toBe(false);
  });

  it('renders nothing with the setting off', async () => {
    schedule = { ...schedule, nextAdAt: startSeconds + threeMinutes };
    const wrapper = setup({ statusStrip: false });

    await flushPromises();

    expect(stripOf(wrapper).exists()).toBe(false);
  });

  it('skips a kind that is switched off', async () => {
    schedule = { ...schedule, nextAdAt: startSeconds + threeMinutes };
    const wrapper = setup({ statusHidden: ['adComing'] });

    await flushPromises();
    dashboardHubStatus.value = 'reconnecting';
    await nextTick();
    await tick(5_000);

    expect(stripOf(wrapper).attributes('data-kind')).toBe('connectionLost');
    expect(wrapper.find('[data-status-more]').exists()).toBe(false);
  });
});
