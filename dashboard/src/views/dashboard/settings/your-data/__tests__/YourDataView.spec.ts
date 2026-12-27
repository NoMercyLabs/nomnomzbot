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
import { createMemoryHistory, createRouter } from 'vue-router';

import { activeChannelId } from '@/api/activeChannel';
import { i18n } from '@/i18n';
import { dashboardNav } from '@/layouts/dashboard/navigation';

import { dashboardSettingsRoutes } from '../../route';
import YourDataView from '../YourDataView.vue';
import en from '../i18n/en.json';

type Body = Record<string, unknown>;
type Call = {
  method: string;
  path: string;
  body?: Body;
  params?: Body;
};
type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};

const calls: Call[] = [];
let consents: Body[] = [];
let requests: Body[] = [];
let chatMessagesTotal = 0;
let spokenPhrasesTotal = 0;
let optOutState = { thisChannel: false, everyChannel: false };

// The fake bot keeps the choice, so a page that reads it again shows what was stored.
function setOptOut(path: string, params: Body | undefined, stopped: boolean): void {
  if (!path.endsWith('/gdpr/opt-out')) return;

  const { everyChannel } = (params as { query: { everyChannel: boolean } }).query;

  optOutState = everyChannel
    ? { ...optOutState, everyChannel: stopped }
    : { ...optOutState, thisChannel: stopped };
}

const ok = (data: unknown): Answer => ({ data: { data }, response: { status: 200, ok: true } });

const consent = (type: string, status: string, extra: Body = {}): Body => ({
  id: `id-${type}`,
  broadcasterId: null,
  subjectUserId: 'u1',
  consentType: type,
  status,
  lawfulBasis: 'consent',
  consentVersion: 'v2',
  grantedAt: '2026-10-01T10:00:00Z',
  withdrawnAt: null,
  expiresAt: null,
  ...extra,
});

const request = (id: string, extra: Body = {}) => ({
  id,
  subjectUserId: 'u1',
  subjectIdHash: 'h',
  broadcasterId: null,
  requestType: 'export',
  requestedBy: 'self_service',
  status: 'completed',
  scope: 'deployment',
  cryptoShredApplied: false,
  anonymizationApplied: false,
  rowsAffected: 4,
  failureReason: null,
  requestedAt: '2026-10-10T10:00:00Z',
  completedAt: '2026-10-10T10:00:05Z',
  ...extra,
}) as const satisfies Body;

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string): Promise<Answer> => {
      calls.push({ method: 'GET', path });

      if (path.endsWith('/auth/me'))
        return ok({ username: 'stoney' });

      if (path.endsWith('/erasure/preview')) {
        return ok({
          subjectAlreadyAnonymized: false,
          totalRows: 12,
          categories: [
            { categoryKey: 'gdpr_erasure_category_profile', rowCount: 1 },
            { categoryKey: 'gdpr_erasure_category_chat_messages', rowCount: 11 },
            { categoryKey: 'gdpr_erasure_category_sessions', rowCount: 0 },
          ],
        });
      }

      if (path.endsWith('/gdpr/export')) {
        return ok({
          erasureRequestId: 'r1',
          exportFormat: 'json',
          exportLocation: 'inline',
          sizeBytes: 321,
          rowsAffected: 7,
          generatedAt: '2026-10-18T09:30:00Z',
          document: '{"profile":{"name":"stoney"}}',
          chatMessagesIncluded: Math.min(chatMessagesTotal, 10_000),
          chatMessagesTotal,
          spokenPhrasesIncluded: Math.min(spokenPhrasesTotal, 10_000),
          spokenPhrasesTotal,
        });
      }

      if (path.endsWith('/gdpr/consents'))
        return ok(consents);

      if (path.endsWith('/gdpr/opt-out'))
        return ok({ ...optOutState });

      return { data: { data: requests, hasMore: false }, response: { status: 200, ok: true } };
    },
    POST: async (path: string, options: { body?: Body; params?: Body }): Promise<Answer> => {
      calls.push({
        method: 'POST',
        path,
        body: options.body,
        params: options.params,
      });

      setOptOut(path, options.params, true);

      return ok(request('new', { status: 'completed' }));
    },
    DELETE: async (path: string, options: { params?: Body }): Promise<Answer> => {
      calls.push({
        method: 'DELETE',
        path,
        params: options.params,
      });

      setOptOut(path, options.params, false);

      return ok({});
    },
  },
}));

const downloads: {
  name: string;
  body: string;
  type: string;
}[] = [];

vi.mock('@/lib/download', () => ({
  downloadText: (name: string, body: string, type: string): void => {
    downloads.push({
      name,
      body,
      type,
    });
  },
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  calls.length = 0;
  downloads.length = 0;
  chatMessagesTotal = 3;
  spokenPhrasesTotal = 2;

  consents = [consent('age_18_gambling', 'granted')];
  optOutState = { thisChannel: false, everyChannel: false };
  activeChannelId.value = 'channel-1';

  requests = [request('r-done'), request('r-bad', {
    requestType: 'erasure',
    status: 'failed',
    failureReason: 'Key store offline',
  })];

  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  activeChannelId.value = null;
});

async function settle(): Promise<void> {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
}

async function open(): Promise<void> {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  mounted = mount(YourDataView, {
    attachTo: document.body,
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await settle();
}

const q = <T extends Element>(selector: string): T => document.body.querySelector<T>(selector) as T;
const consentRow = (type: string): HTMLElement => q(`[data-consent="${type}"]`);

async function click(el: HTMLElement): Promise<void> {
  el.click();
  await settle();
}

const callTo = (method: string, suffix: string): Call | undefined =>
  calls.find((call) => call.method === method && call.path.endsWith(suffix));

describe('Your data export', () => {
  it('downloads the exported document as a JSON file named for its day', async () => {
    await open();
    await click(q('[data-export]'));

    expect(downloads).toEqual([
      {
        name: 'nomnomzbot-my-data-2026-10-18.json',
        body: '{"profile":{"name":"stoney"}}',
        type: 'application/json',
      },
    ]);

    expect(q('[data-export-result]').textContent).toContain('7 records');
    expect(q('[data-export-result]').textContent).not.toContain('newest');
  });

  it('says how many chat messages there are when the file holds only the newest', async () => {
    chatMessagesTotal = 10_002;
    await open();
    await click(q('[data-export]'));

    expect(q('[data-export-result]').textContent)
      .toContain('The file holds the newest 10,000 of your 10,002 chat messages.');

    expect(q('[data-export-result]').textContent).not.toContain('spoken phrases');
  });

  it('says how many spoken phrases there are when the file holds only the newest', async () => {
    spokenPhrasesTotal = 10_003;
    await open();
    await click(q('[data-export]'));

    expect(q('[data-export-result]').textContent)
      .toContain('The file holds the newest 10,000 of your 10,003 spoken phrases.');

    expect(q('[data-export-result]').textContent).not.toContain('chat messages');
  });

  it('names both lists when the file leaves out some of each', async () => {
    chatMessagesTotal = 10_002;
    spokenPhrasesTotal = 10_003;
    await open();
    await click(q('[data-export]'));

    expect(q('[data-export-result]').textContent).toContain('10,002 chat messages.');
    expect(q('[data-export-result]').textContent).toContain('10,003 spoken phrases.');
  });
});

describe('Your data consents', () => {
  const consentSwitch = (): HTMLElement =>
    consentRow('age_18_gambling').querySelector<HTMLElement>('button[role="switch"]') as HTMLElement;

  it('withdraws a granted consent with a DELETE for its type', async () => {
    await open();

    expect(consentSwitch().getAttribute('aria-checked')).toBe('true');

    await click(consentSwitch());

    const sent = callTo('DELETE', '/consents/{consentType}');

    expect(sent?.params).toMatchObject({ path: { consentType: 'age_18_gambling' } });
    expect(callTo('POST', '/gdpr/consents')).toBeUndefined();
  });

  it('names the legal basis in words, not as its code', async () => {
    consents = [consent('age_18_gambling', 'granted', { lawfulBasis: 'legitimate_interest' })];
    await open();

    expect(consentRow('age_18_gambling').textContent).toContain('Legal basis: legitimate interest');
  });

  it('grants a withdrawn consent again with its own legal basis and version', async () => {
    consents = [consent('age_18_gambling', 'withdrawn')];
    await open();

    expect(consentSwitch().getAttribute('aria-checked')).toBe('false');

    await click(consentSwitch());

    expect(callTo('POST', '/gdpr/consents')?.body).toMatchObject({
      consentType: 'age_18_gambling',
      lawfulBasis: 'consent',
      consentVersion: 'v2',
    });
  });
});

describe('Your data requests', () => {
  it('lists each request with its state and shows why a failed one failed', async () => {
    await open();

    expect(q('[data-request="r-done"]').textContent).toContain(en.dashboard.settings.yourData.requests.status.completed);
    expect(q('[data-request="r-bad"]').textContent).toContain(en.dashboard.settings.yourData.requests.status.failed);
    expect(q('[data-request="r-bad"] [data-failure]').textContent).toContain('Key store offline');
    expect(q('[data-request="r-done"] [data-failure]')).toBeNull();
  });

  it('shows a request the bot works on in words, not as its code', async () => {
    requests = [request('r-now', { status: 'running' })];
    await open();

    expect(q('[data-request="r-now"]').textContent).toContain('Running');
    expect(q('[data-request="r-now"]').textContent).not.toContain('running');
  });
});

describe('Your data erasure', () => {
  it('counts what it would destroy before it asks and sends nothing until the confirm', async () => {
    await open();
    await click(q('[data-erase]'));

    expect(callTo('GET', '/erasure/preview')).toBeDefined();
    expect(callTo('POST', '/gdpr/erasure')).toBeUndefined();

    const dialog = document.body.textContent ?? '';

    expect(dialog).toContain('11 chat messages');
    expect(dialog).toContain('1 profile');
    expect(dialog).not.toContain('sessions');
  });

  it('requests the erasure only after the sign-in name is typed and confirmed', async () => {
    await open();
    await click(q('[data-erase]'));
    await click(q('[data-confirm-action]'));

    expect(callTo('POST', '/gdpr/erasure')).toBeUndefined();

    const typed = q<HTMLInputElement>('[data-confirm-typed]');

    typed.value = 'stoney';
    typed.dispatchEvent(new Event('input', { bubbles: true }));
    await settle();
    await click(q('[data-confirm-action]'));

    const order = calls.map((call) => call.method + call.path.slice(call.path.lastIndexOf('/')));

    expect(order.indexOf('GET/preview')).toBeLessThan(order.indexOf('POST/erasure'));
    expect(q('[data-notice]').textContent).toContain(en.dashboard.settings.yourData.erase.requested);
  });
});

describe('Your data use', () => {
  const change = (reach: string): string | undefined =>
    q<HTMLElement>(`[data-reach-row="${reach}"]`).querySelector<HTMLElement>('[data-change]')?.dataset.change;
  const press = (reach: string): Promise<void> =>
    click(q(`[data-reach-row="${reach}"] [data-change]`));
  const words = en.dashboard.settings.yourData.optOut;

  it.each([
    [false, false, 'stop', 'stop', words.channel.allowed, words.every.allowed],
    [true, false, 'allow', 'stop', words.channel.stopped, words.every.allowed],
    [false, true, undefined, 'allow', words.channel.stoppedByEvery, words.every.stopped],
    [true, true, undefined, 'allow', words.channel.stoppedBoth, words.every.stopped],
  ])('with channel %s and every %s offers only the action that applies', async (
    thisChannel,
    everyChannel,
    channelAction,
    everyAction,
    channelText,
    everyText,
  ) => {
    optOutState = { thisChannel, everyChannel };
    await open();

    expect(change('channel')).toBe(channelAction);
    expect(change('every')).toBe(everyAction);
    expect(q('[data-reach-row="channel"]').textContent).toContain(channelText);
    expect(q('[data-reach-row="every"]').textContent).toContain(everyText);
  });

  it('stops use in this channel only after the confirm, then shows the new state', async () => {
    await open();
    await press('channel');

    expect(callTo('POST', '/gdpr/opt-out')).toBeUndefined();

    await click(q('[data-form-action]'));

    expect(callTo('POST', '/gdpr/opt-out')?.params).toMatchObject({ query: { everyChannel: false } });
    expect(change('channel')).toBe('allow');
  });

  it('offers only the every-channel row to a person with no channel selected', async () => {
    activeChannelId.value = null;
    await open();

    expect(q('[data-reach-row="channel"]')).toBeNull();
    expect(change('every')).toBe('stop');
  });

  it('stops use in every channel from the every-channel row', async () => {
    await open();
    await press('every');
    await click(q('[data-form-action]'));

    expect(callTo('POST', '/gdpr/opt-out')?.params).toMatchObject({ query: { everyChannel: true } });
    expect(change('every')).toBe('allow');
  });

  it('allows use again in the reach of the row, then shows the new state', async () => {
    optOutState = { thisChannel: false, everyChannel: true };
    await open();
    await press('every');
    await click(q('[data-form-action]'));

    expect(callTo('DELETE', '/gdpr/opt-out')?.params).toMatchObject({ query: { everyChannel: true } });
    expect(change('every')).toBe('stop');
    expect(change('channel')).toBe('stop');
  });
});

describe('Your data route', () => {
  // The entry is in the person's own menu of the dashboard sidebar since WP-SHR-94.
  it('opens the real page from the sidebar entry, not a coming-soon scaffold', async () => {
    const entry = dashboardNav
      .flatMap((group) => group.entries)
      .find((item) => item.route === 'dashboard-settings-your-data');
    const record = dashboardSettingsRoutes.find((route) => route.name === 'dashboard-settings-your-data');
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [{ ...record!, path: `/app/${record!.path}` }],
    });
    const loaded = await (record!.component as () => Promise<{ default: unknown }>)();

    expect(entry).toBeDefined();
    expect(router.resolve({ name: 'dashboard-settings-your-data' }).path).toBe('/app/settings/your-data');

    expect(record?.meta).toEqual({
      open: true,
      titleKey: 'frame.nav.settingsPages.yourData',
    });

    expect(loaded.default).toBe(YourDataView);
  });
});
