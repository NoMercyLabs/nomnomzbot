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
import { ref } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import { i18n } from '@/i18n';
import { settingsNav } from '@/layouts/dashboard/settingsNavigation';

import { dashboardSettingsRoutes } from '../../route';
import CustomEventFeedsView from '../CustomEventFeedsView.vue';
import { feedDraft, feedForm, withPreset } from '../eventFeedForm';
import en from '../i18n/en.json';
import nl from '../i18n/nl.json';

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
let feeds: Body[] = [];
const held: string[] = ['customdata:read', 'customdata:write'];

const ok = (data: unknown): Answer => ({ data: { data }, response: { status: 200, ok: true } });

const feed = (id: string, name: string, extra: Body = {}) => ({
  id,
  name,
  displayName: `Feed ${name}`,
  sourceKind: 'poll',
  presetKey: null,
  endpointUrl: `https://example.test/${name}`,
  hasAuthSecret: true,
  fieldMap: { bpm: '$.heart.bpm' },
  pollIntervalSeconds: 15,
  isEnabled: false,
  lastReceivedAt: null,
  fieldErrors: {},
  inboundUrl: null,
  ...extra,
}) as const satisfies Body;

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string): Promise<Answer> => {
      calls.push({ method: 'GET', path });

      if (path.endsWith('/roles/effective/me'))
        return ok({ heldActionKeys: held });

      if (path.endsWith('/blast-radius')) {
        return ok({
          categories: [{
            categoryKey: 'event_responses',
            count: 3,
            sample: [],
          }],
          isMinimum: false,
          totalReferences: 3,
        });
      }

      if (path.endsWith('/presets'))
        return ok([]);

      return { data: { data: feeds, hasMore: false }, response: { status: 200, ok: true } };
    },
    POST: async (path: string, options: { body?: Body; params?: Body }): Promise<Answer> => {
      calls.push({
        method: 'POST',
        path,
        body: options.body,
        params: options.params,
      });

      return ok(feed('f9', 'made'));
    },
    PUT: async (path: string, options: { body?: Body; params?: Body }): Promise<Answer> => {
      calls.push({
        method: 'PUT',
        path,
        body: options.body,
        params: options.params,
      });

      return ok(feed('f1', 'heartrate'));
    },
    DELETE: async (path: string, options: { params?: Body }): Promise<Answer> => {
      calls.push({
        method: 'DELETE',
        path,
        params: options.params,
      });

      return { response: { status: 204, ok: true } };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  calls.length = 0;

  feeds = [
    feed('f1', 'heartrate', { isEnabled: false, lastReceivedAt: '2026-10-18T10:00:00Z' }),
    feed('f2', 'ticker', {
      isEnabled: true,
      sourceKind: 'push',
      inboundUrl: 'https://bot.test/in/f2',
      fieldErrors: { bpm: 'No value at $.heart.bpm' },
    }),
  ];

  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function settle(): Promise<void> {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
}

async function open(): Promise<void> {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/app/settings/custom-event-feeds', component: { template: '<div />' } }],
  });

  await router.push('/app/settings/custom-event-feeds');

  mounted = mount(CustomEventFeedsView, {
    attachTo: document.body,
    global: { plugins: [i18n, createPinia(), router, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await settle();
}

const q = <T extends Element>(selector: string): T => document.body.querySelector<T>(selector) as T;
const row = (name: string): HTMLElement => q(`[data-feed-name="${name}"]`);
const switchOf = (name: string): HTMLElement =>
  row(name).parentElement!.querySelector<HTMLElement>('button[role="switch"]')!;

async function click(el: HTMLElement): Promise<void> {
  el.click();
  await settle();
}

async function type(el: HTMLInputElement | HTMLTextAreaElement, value: string): Promise<void> {
  el.value = value;
  el.dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
}

const callTo = (method: string, suffix: string): Call | undefined =>
  calls.find((call) => call.method === method && call.path.endsWith(suffix));

describe('Custom event feeds', () => {
  it('lists each feed with the event it makes, its kind and its switch, with a sort like Commands', async () => {
    await open();

    expect(q('[data-list-sort]')).not.toBeNull();
    expect(row('heartrate').textContent).toContain('Feed heartrate');
    expect(row('heartrate').textContent).toContain('custom.heartrate · Check an address');
    expect(row('ticker').textContent).toContain('custom.ticker · Source posts to us');
    expect(switchOf('heartrate').getAttribute('aria-checked')).toBe('false');
    expect(switchOf('ticker').getAttribute('aria-checked')).toBe('true');
    expect(q('[data-row-edit], [data-row-delete]')).toBeNull();
  });

  it('shows in the open feed when data last came', async () => {
    const never = en.dashboard.settings.customEventFeeds.neverReceived;

    await open();
    await click(row('heartrate'));

    expect(q('[data-last-received]').textContent).not.toContain(never);

    await click(row('ticker'));

    expect(q('[data-last-received]').textContent).toContain(never);
  });

  it('marks a feed with failed fields in the list and names the fields in its editor', async () => {
    await open();

    expect(document.body.querySelectorAll('[data-feed-failed]')).toHaveLength(1);

    await click(row('ticker'));

    expect(q('[data-field-errors]').textContent).toContain('These fields failed on the last data: bpm');
    expect(q('[data-field-errors]').getAttribute('data-tone')).toBe('error');

    await click(row('heartrate'));

    expect(q('[data-field-errors]')).toBeNull();
  });

  it('says why a feed stopped by itself, in the list and in its editor', async () => {
    feeds = [feed('f1', 'heartrate', {
      lastError: { kind: 'http_status', httpStatus: 500 },
      stoppedAt: '2026-10-18T10:00:00Z',
    })];

    await open();

    expect(row('heartrate').parentElement!.textContent).toContain('Stopped');

    await click(row('heartrate'));

    expect(q('[data-feed-error]').textContent).toContain('This feed stopped by itself');
    expect(q('[data-feed-error]').textContent).toContain('The address answered with error 500.');
    expect(q('[data-feed-error]').getAttribute('data-tone')).toBe('error');
  });

  it.each([
    ['not_allowed', 'The address is not on your allowed list.'],
    ['no_address', 'The feed has no usable address.'],
    ['unreachable', 'The address could not be reached.'],
    ['timeout', 'The address did not answer in time.'],
    ['too_large', 'The data was too large.'],
    ['other', 'The check failed for another reason.'],
    ['a_kind_from_a_newer_bot', 'The check failed for another reason.'],
  ])('says in plain words why the last check failed: %s', async (kind, words) => {
    feeds = [feed('f1', 'heartrate', { isEnabled: true, lastError: { kind, httpStatus: null } })];

    await open();

    expect(row('heartrate').parentElement!.textContent).toContain('Last check failed');

    await click(row('heartrate'));

    expect(q('[data-feed-error]').textContent).toContain(words);
    expect(q('[data-feed-error]').textContent).not.toContain('stopped by itself');
  });

  it('says it in Dutch to a Dutch reader', async () => {
    feeds = [feed('f1', 'heartrate', {
      lastError: { kind: 'timeout', httpStatus: null },
      stoppedAt: '2026-10-18T10:00:00Z',
    })];

    i18n.global.mergeLocaleMessage('nl', nl);
    i18n.global.locale.value = 'nl';

    try {
      await open();
      await click(row('heartrate'));

      const said = q('[data-feed-error]').textContent.trim();

      expect(said).not.toBe('');
      expect(said).not.toContain('dashboard.');
      expect(said).not.toContain('stopped by itself');
      expect(said).not.toContain('did not answer in time');
    } finally {
      i18n.global.locale.value = 'en';
    }
  });

  it.each([
    ['refused', 'The connection was refused.'],
    ['dropped', 'The connection dropped.'],
    ['unreadable', 'A message could not be read.'],
  ] as const)('says why a live connection does not work: %s', async (kind, words) => {
    feeds = [feed('f1', 'heartrate', { isEnabled: true, lastError: { kind, httpStatus: null } })];

    await open();
    await click(row('heartrate'));

    expect(q('[data-feed-error]').textContent).toContain(words);

    i18n.global.mergeLocaleMessage('nl', nl);
    i18n.global.locale.value = 'nl';

    try {
      await flushPromises();

      const translated = nl.dashboard.settings.customEventFeeds.lastError[kind];

      expect(q('[data-feed-error]').textContent).toContain(translated);
    } finally {
      i18n.global.locale.value = 'en';
    }
  });

  it('shows no error on a feed that works', async () => {
    await open();
    await click(row('heartrate'));

    expect(q('[data-feed-error]')).toBeNull();
  });

  it('saves a new secret and is clean after it, also when the bot raised the interval', async () => {
    await open();
    await click(row('heartrate'));
    await type(q<HTMLInputElement>('[data-field="secret"]'), 'new-secret');
    await type(q<HTMLInputElement>('[data-field="interval"]'), '5');

    feeds = feeds.map((item) =>
      item.id === 'f1'
        ? { ...item, pollIntervalSeconds: 60 }
        : item);

    await click(q('[data-editor-save]'));

    expect(callTo('PUT', '/custom-data-sources/{id}')?.body).toMatchObject({
      authSecret: 'new-secret',
      pollIntervalSeconds: 5,
      isEnabled: false,
    });

    expect(q<HTMLInputElement>('[data-field="secret"]').value).toBe('');
    expect(q<HTMLInputElement>('[data-field="interval"]').value).toBe('60');
    expect(q<HTMLButtonElement>('[data-editor-save]')?.disabled ?? true).toBe(true);
  });

  it('makes a feed with the typed names, the default poll kind and the field rows', async () => {
    await open();
    await click(q('[data-new-feed]'));
    await type(q<HTMLInputElement>('[data-field="display-name"]'), 'Heart rate');
    await type(q<HTMLInputElement>('[data-field="name"]'), 'pulse');

    await type(q<HTMLInputElement>('[data-field="address"]'), 'https://example.test/pulse');
    await click(q('[data-field-add]'));
    await type(q<HTMLInputElement>('[data-field-name]'), 'bpm');
    await type(q<HTMLInputElement>('[data-field-path]'), '$.hr');
    await click(q('[data-form-action]'));

    expect(callTo('POST', '/custom-data-sources')?.body).toEqual({
      name: 'pulse',
      displayName: 'Heart rate',
      sourceKind: 'poll',
      presetKey: null,
      endpointUrl: 'https://example.test/pulse',
      authSecret: null,
      fieldMap: { bpm: '$.hr' },
      pollIntervalSeconds: 30,
      isEnabled: false,
    });
  });

  it('flips the switch with a PUT of the whole feed, enabled flipped and the secret left empty', async () => {
    await open();
    await click(switchOf('heartrate'));

    const sent = callTo('PUT', '/custom-data-sources/{id}');

    expect(sent?.params).toMatchObject({ path: { id: 'f1' } });

    expect(sent?.body).toEqual({
      name: 'heartrate',
      displayName: 'Feed heartrate',
      sourceKind: 'poll',
      presetKey: null,
      endpointUrl: 'https://example.test/heartrate',
      authSecret: null,
      fieldMap: { bpm: '$.heart.bpm' },
      pollIntervalSeconds: 15,
      isEnabled: true,
    });
  });

  it('counts what the feed reaches before it asks, and deletes only after the confirm', async () => {
    await open();
    await click(row('heartrate'));
    await click(q('[data-editor-delete]'));

    expect(callTo('GET', '/blast-radius')).toBeDefined();
    expect(callTo('DELETE', '/custom-data-sources/{id}')).toBeUndefined();
    expect(document.body.textContent).toContain('3');

    await click(q('[data-confirm-action]'));

    expect(callTo('DELETE', '/custom-data-sources/{id}')?.params).toMatchObject({ path: { id: 'f1' } });

    const order = calls.map((call) => call.method + call.path.slice(call.path.lastIndexOf('/')));

    expect(order.indexOf('GET/blast-radius')).toBeLessThan(order.indexOf('DELETE/{id}'));
  });

  it('sends the sample payload the streamer typed to the feed test', async () => {
    await open();
    await click(row('heartrate'));
    await click(q('[data-feed-test]'));
    await type(q<HTMLTextAreaElement>('[data-field="payload"]'), '{"heart":{"bpm":88}}');
    await click(q('[data-form-action]'));

    const sent = callTo('POST', '/{id}/test');

    expect(sent?.params).toMatchObject({ path: { id: 'f1' } });
    expect(sent?.body).toEqual({ samplePayload: '{"heart":{"bpm":88}}' });
    expect(q('[data-test-sent]')).not.toBeNull();
  });
});

describe('A feed made from a service', () => {
  it('gets the address and the fields of that service, and keeps the names already typed', () => {
    const typed = {
      ...feedForm(null),
      name: 'pulse',
      displayName: 'Heart rate',
      kind: 'socket',
    } as const;

    const form = withPreset(typed, 'pulsoid', [{
      key: 'pulsoid',
      displayName: 'Pulsoid',
      sourceKind: 'socket',
      endpointUrl: 'wss://pulse.test/live?access_token=',
      fieldMap: { bpm: '$.data.heart_rate' },
    }]);

    expect(feedDraft(form, false)).toMatchObject({
      name: 'pulse',
      displayName: 'Heart rate',
      sourceKind: 'socket',
      presetKey: 'pulsoid',
      endpointUrl: 'wss://pulse.test/live?access_token=',
      fieldMap: { bpm: '$.data.heart_rate' },
    });
  });
});

describe('Custom event feeds route', () => {
  it('opens the real page from the sidebar entry, not a coming-soon scaffold', async () => {
    const entry = settingsNav
      .flatMap((group) => group.entries)
      .find((item) => item.route === 'dashboard-settings-custom-event-feeds');
    const record = dashboardSettingsRoutes.find((route) => route.name === 'dashboard-settings-custom-event-feeds');
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [{ ...record!, path: `/app/${record!.path}` }],
    });
    const loaded = await (record!.component as () => Promise<{ default: unknown }>)();

    expect(entry).toBeDefined();

    expect(router.resolve({ name: 'dashboard-settings-custom-event-feeds' }).path).toBe(
      '/app/settings/custom-event-feeds',
    );

    expect(record?.meta).toEqual({
      navMode: 'settings',
      action: 'customdata:read',
      titleKey: 'frame.nav.settingsPages.customEventFeeds',
    });

    expect(loaded.default).toBe(CustomEventFeedsView);
  });
});
