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
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { computed } from 'vue';

import type { ChatIdentity } from '@/api/chatIdentity';
import type { TwitchBadgeChoice, TwitchWebAccess } from '@/api/chatWebAccess';
import { i18n } from '@/i18n';
import common from '@/i18n/locales/en.json';

import en from '../i18n/en.json';
import ChatIdentityPanel from '../components/ChatIdentityPanel.vue';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { ok: boolean; status: number };
};

const http = vi.hoisted(() => ({
  GET: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
  PUT: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
  POST: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
  DELETE: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
  use: vi.fn<() => void>(),
}));

vi.mock('@/api/client', () => ({ client: http }));
const access = vi.hoisted(() => ({ allowed: true }));

vi.mock('@/api/access', () => ({ useChannelAccess: () => ({ can: () => access.allowed }) }));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({
    channelId: computed(() => 'c1'),
    current: computed(() => ({ login: 'stoney_eagle' })),
  }),
}));

const ok = { ok: true, status: 200 } as const satisfies Answer['response'];

const identity: ChatIdentity = {
  displayName: 'Stoney_Eagle',
  color: '#0000FF',
  canManageColor: true,
  colorScope: 'user:manage:chat_color',
  namedColors: [
    { name: 'blue', hex: '#0000FF' },
    { name: 'hot_pink', hex: '#FF69B4' },
  ],
  badges: [],
};

// The web-access state is owner-only on the server; a person who is not the owner gets a refusal.
const refused = { error: { status: 'error' }, response: { ok: false, status: 401 } } as const satisfies Answer;

const badgeChoice: TwitchBadgeChoice = {
  badges: [
    {
      setId: 'subscriber',
      version: '12',
      title: '1-Year Subscriber',
      imageUrl: 'https://x/sub.png',
    },
    {
      setId: 'premium',
      version: '1',
      title: 'Prime Gaming',
      imageUrl: 'https://x/prime.png',
    },
  ],
  selectedSetId: 'premium',
  selectedVersion: '1',
};

function webAccess(state: string, reason: string | null = null): TwitchWebAccess {
  return {
    hasToken: state !== 'unknown',
    capabilities: [{
      name: 'worn_badge',
      state,
      reason,
      changedAt: null,
    }],
  };
}

let mounted: VueWrapper | null = null;

async function open(answer: ChatIdentity, web: TwitchWebAccess | null = null): Promise<VueWrapper> {
  http.GET.mockImplementation(async (path) => {
    if (path.endsWith('/web-access'))
      return web === null
        ? refused
        : { data: { data: web }, response: ok };

    if (path.endsWith('/badge-choice'))
      return { data: { data: badgeChoice }, response: ok };

    return { data: { data: answer }, response: ok };
  });

  const queries: QueryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  mounted = mount(ChatIdentityPanel, {
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await flushPromises();

  return mounted;
}

beforeEach(() => {
  i18n.global.mergeLocaleMessage('en', en);
  http.GET.mockReset();
  http.PUT.mockReset();
  http.POST.mockReset();
  http.DELETE.mockReset();
  access.allowed = true;
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
});

const campaignId = 'campaign 39863651 ccb53dd5 53b1 46d1 83d5 4cf977134ba3 mw';

const wearing: ChatIdentity = {
  ...identity,
  badges: [
    {
      setId: 'broadcaster',
      id: '1',
      urls: { 1: 'https://x/b1.png', 2: 'https://x/b2.png' },
    },
    {
      setId: 'subscriber',
      id: '12',
      urls: { 1: 'https://x/s1.png' },
    },
    {
      setId: campaignId,
      id: '1',
      urls: { 1: 'https://x/c1.png' },
    },
  ],
};

describe('Chat identity panel badges', () => {
  it('lists each badge by its real title and never prints a raw set id', async () => {
    const view = await open(wearing);
    const listed = view.findAll('[data-test="badges"] li');

    expect(listed.map((item) => item.text())).toEqual(['Broadcaster', 'Twitch subscriber', '']);
  });

  it('names a badge with no known title by its id for assistive tech only', async () => {
    const view = await open(wearing);
    const unknown = view.get('[data-test="badges"] li:nth-child(3) img');

    expect(unknown.attributes('alt')).toBe(campaignId);
  });

  it('draws the preview badges with the same titles and no raw id text', async () => {
    const view = await open(wearing);
    const marks = view.findAll('[data-test="preview"] img[data-badge]');

    expect(marks.map((mark) => mark.attributes('alt'))).toEqual([
      'Broadcaster',
      'Twitch subscriber',
      campaignId,
    ]);
  });

  it('keeps the name and the message in one text flow, not two flex columns', async () => {
    const view = await open(wearing);
    const line = view.get('[data-test="preview"] p');

    expect(line.find('[data-test="name"]').exists()).toBe(true);
    expect(line.text()).toContain(en.dashboard.chat.identity.sample);
    expect(line.classes()).not.toContain('flex');
  });
});

describe('Chat identity panel color', () => {
  it('starts the hex field at the current color', async () => {
    const view = await open(identity);

    expect(view.get<HTMLInputElement>('[data-test="hex"]').element.value).toBe('#0000FF');
  });

  it('keeps Apply color off until the hex differs from the current color', async () => {
    const view = await open(identity);

    expect(view.get('[data-test="apply-hex"]').attributes('disabled')).toBeDefined();

    await view.get('[data-test="hex"]').setValue('#123456');

    expect(view.get('[data-test="apply-hex"]').attributes('disabled')).toBeUndefined();
  });

  it('marks the chosen swatch for assistive tech and with a check, and no other', async () => {
    const view = await open(identity);
    const chosen = view.get('[data-test="swatch-blue"]');
    const other = view.get('[data-test="swatch-hot_pink"]');

    expect(chosen.attributes('aria-checked')).toBe('true');
    expect(chosen.find('[data-chosen-mark]').exists()).toBe(true);
    expect(other.attributes('aria-checked')).toBe('false');
    expect(other.find('[data-chosen-mark]').exists()).toBe(false);
  });
});

describe('Chat identity panel', () => {
  it('shows the gated empty state, not plain text, when the person may not read the identity', async () => {
    access.allowed = false;
    const panel = await open(identity);
    const gated = panel.find('[data-slot="panel-empty"]');

    expect(gated.attributes('data-empty-kind')).toBe('gated');
    expect(gated.text()).toBe(en.dashboard.chat.identity.noAccess);
  });

  it('sends the color name when a swatch is clicked', async () => {
    http.PUT.mockResolvedValue({ data: { data: identity }, response: ok });

    const view = await open(identity);

    await view.get('[data-test="swatch-hot_pink"]').trigger('click');
    await flushPromises();

    const [, init] = http.PUT.mock.calls[0] as [string, { body: unknown }];

    expect(init.body).toEqual({ color: 'hot_pink' });
  });

  it('shows the reason when Twitch refuses a hex color', async () => {
    http.PUT.mockResolvedValue({
      error: { status: 'error', message: 'Hex colors need Turbo or Prime.' },
      response: { ok: false, status: 403 },
    });

    const view = await open(identity);

    await view.get('[data-test="hex"]').setValue('123456');
    await view.get('form').trigger('submit');
    await flushPromises();

    const [, init] = http.PUT.mock.calls[0] as [string, { body: unknown }];

    expect(init.body).toEqual({ color: '#123456' });
    expect(view.get('[data-test="refusal"]').text()).not.toBe('');
  });

  it('offers re-consent and disables the swatches when the scope is missing', async () => {
    const view = await open({ ...identity, canManageColor: false });

    expect(view.find('[data-test="regrant"]').exists()).toBe(true);
    expect(view.get('[data-test="swatch-blue"]').attributes('disabled')).toBeDefined();
  });

  it.each([
    ['authorized', common.common.regrantDialog.doneTitle],
    ['expired', common.common.regrant.expired],
    ['denied', common.common.regrant.denied],
  ])('ends the guided re-consent on %s: the dialog says so, and an approval reads the identity again', async (status, text) => {
    vi.useFakeTimers();
    i18n.global.mergeLocaleMessage('en', common);

    http.POST.mockImplementation(async (path) =>
      path.endsWith('/device/poll')
        ? { data: { data: { status, auth: null } }, response: ok }
        : {
            data: {
              data: {
                deviceCode: 'dev-1',
                userCode: 'ABCD-EFGH',
                verificationUri: 'https://www.twitch.tv/activate',
                interval: 5,
                expiresIn: 600,
                requestedScopes: ['user:manage:chat_color'],
              },
            },
            response: ok,
          });

    const view = await open({ ...identity, canManageColor: false });
    const reads = () => http.GET.mock.calls.length;
    const before = reads();

    await view.get('[data-test="regrant"]').trigger('click');
    await flushPromises();
    document.body.querySelector<HTMLElement>('[data-action="regrant-start"]')?.click();
    await flushPromises();

    const dialog = () => document.body.querySelector('[data-slot="regrant-dialog"]');

    expect(dialog()?.querySelector('[data-slot="regrant-code"]')?.textContent).toContain('ABCD-EFGH');

    // Twitch now holds the scope: only an approval reads that again.
    http.GET.mockResolvedValue({ data: { data: identity }, response: ok });
    await vi.advanceTimersByTimeAsync(5000);
    await flushPromises();

    expect(dialog()?.textContent).toContain(text);
    expect(dialog()?.querySelector('[data-slot="regrant-code"]')).toBeNull();

    expect(reads() - before).toBe(status === 'authorized'
      ? 1
      : 0);

    expect(view.find('[data-test="regrant"]').exists()).toBe(status !== 'authorized');
    vi.useRealTimers();
  });

  it('says badges are chosen on Twitch and links to the channel chat popout', async () => {
    const view = await open(identity);
    const note = view.get('[data-test="badge-note"]').text();
    const link = view.get('[data-test="choose-badges"]');

    expect(note).not.toContain('no way');
    expect(note).toContain('Chat Identity');
    expect(link.text()).toBe('Choose on Twitch');
    expect(link.attributes('href')).toBe('https://www.twitch.tv/popout/stoney_eagle/chat');
    expect(link.attributes('target')).toBe('_blank');
    expect(link.attributes('rel')).toContain('noopener');
  });

  it('hides the opt-in from a person the server refuses it to, and keeps the Twitch link', async () => {
    const view = await open(identity);

    expect(view.find('[data-test="web-access"]').exists()).toBe(false);
    expect(view.find('[data-test="choose-badges"]').exists()).toBe(true);
  });

  it('warns that the token is the whole account before the field, and saves the trimmed token', async () => {
    http.PUT.mockResolvedValue({ data: { data: webAccess('working') }, response: ok });

    const view = await open(identity, webAccess('unknown'));
    const section = view.get('[data-test="web-access"]').html();
    const warningAt = section.indexOf('data-test="web-warning"');
    const fieldAt = section.indexOf('data-test="web-token"');

    expect(view.get('[data-test="web-warning"]').text()).toContain('whole Twitch account');
    expect(warningAt).toBeLessThan(fieldAt);
    expect(view.get('[data-test="web-token"]').attributes('type')).toBe('password');

    await view.get('[data-test="web-token"]').setValue('  secret-token  ');
    await view.get('[data-test="web-access"] form').trigger('submit');
    await flushPromises();

    const [path, init] = http.PUT.mock.calls[0] as [string, { body: unknown }];

    expect(path).toContain('/web-access');
    expect(init.body).toEqual({ token: 'secret-token' });
    expect(view.find('[data-test="web-saved"]').exists()).toBe(true);
    expect(view.find('[data-test="web-token"]').exists()).toBe(false);
  });

  it('lets the owner wear another badge while the capability works, without the Twitch link', async () => {
    http.PUT.mockResolvedValue({ data: { data: badgeChoice }, response: ok });

    const view = await open(identity, webAccess('working'));
    const worn = view.get('[data-test="wear-premium"]');

    expect(worn.attributes('aria-checked')).toBe('true');
    expect(view.find('[data-test="choose-badges"]').exists()).toBe(false);

    await view.get('[data-test="wear-subscriber"]').trigger('click');
    await flushPromises();

    const [path, init] = http.PUT.mock.calls[0] as [string, { body: unknown }];

    expect(path).toContain('/badge-choice');
    expect(init.body).toEqual({ setId: 'subscriber', version: '12' });
  });

  it('hides the badge choice when the capability is broken, names it, and keeps the rest of the panel', async () => {
    const view = await open(identity, webAccess('broken', 'shape_changed'));

    expect(view.find('[data-test="badge-choice"]').exists()).toBe(false);
    expect(view.find('[data-test="choose-badges"]').exists()).toBe(true);
    expect(view.get('[data-test="web-broken"]').text()).toContain('Choose your badge is hidden');
    expect(view.find('[data-test="swatch-blue"]').exists()).toBe(true);
    expect(http.GET.mock.calls.some(([path]) => path.endsWith('/badge-choice'))).toBe(false);
  });

  it('removes the token with one button', async () => {
    http.DELETE.mockResolvedValue({ data: { data: webAccess('unknown') }, response: ok });

    const view = await open(identity, webAccess('working'));

    await view.get('[data-test="web-remove"]').trigger('click');
    await flushPromises();

    expect(http.DELETE).toHaveBeenCalledTimes(1);
    expect(view.find('[data-test="web-token"]').exists()).toBe(true);
    expect(view.find('[data-test="badge-choice"]').exists()).toBe(false);
  });
});
