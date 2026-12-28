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
import { ref } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import { i18n } from '@/i18n';
import { settingsNav } from '@/layouts/dashboard/settingsNavigation';
import { formatTime } from '@/lib/time';

import { dashboardSettingsRoutes } from '../../route';
import ApiDevicesView from '../ApiDevicesView.vue';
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
let tokens: Body[] = [];
const held: string[] = ['automation:tokens:read', 'automation:tokens:write'];

const step = (type: string, category: string) => ({
  type,
  category: { key: `pipeline.category.${category}` },
  description: { key: `pipeline.${type}.description` },
  fields: [],
}) as const satisfies Body;

const catalog = {
  actions: [
    step('music_play', 'music'),
    step('obs_set_scene', 'obs'),
    step('send_message', 'chat'),
  ],
  conditions: [],
} as const satisfies Body;

// What the bot answers to a new key and to a changed list of steps.
let createAnswer: Answer | undefined;
let stepsAnswer: Answer | undefined;
let catalogFails = false;

const ok = (data: unknown): Answer => ({ data: { data }, response: { status: 200, ok: true } });
const token = (id: string, name: string, extra: Body = {}) => ({
  id,
  name,
  tokenPrefix: `nnz_${id}`,
  scopes: ['invoke', 'read'],
  allowedPipelineIds: [],
  lastUsedAt: null,
  expiresAt: null,
  revokedAt: null,
  createdAt: '2026-10-01T10:00:00Z',
  ...extra,
}) as const satisfies Body;

const refusedWith = (status: number, code: string, message: string): Answer => ({
  error: {
    status: 'error',
    code,
    message,
  },
  response: { status, ok: false },
});

const wrongCode = refusedWith(401, 'UNAUTHENTICATED', 'Invalid or expired pairing code.');

const device = {
  deviceKind: 'streamdeck',
  deviceName: 'Office Deck',
  scopes: ['invoke', 'read', 'events'],
  expiresAt: '2026-12-24T12:10:00Z',
} as const satisfies Body;

// What the bot answers to each look in turn, then the device above; and to every approve.
let pendingAnswers: (Answer | Promise<Answer>)[] = [];
let approveAnswer: Answer = ok(true);

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string): Promise<Answer> => {
      calls.push({ method: 'GET', path });

      if (path.endsWith('/roles/effective/me'))
        return ok({ heldActionKeys: held });

      if (path.endsWith('/automation/tokens'))
        return { data: { data: tokens, hasMore: false }, response: { status: 200, ok: true } };

      if (path.endsWith('/automation/events/catalog'))
        return ok([{ publicName: 'song.changed', description: 'The song changed.' }]);

      return { data: { data: [], hasMore: false }, response: { status: 200, ok: true } };
    },
    POST: async (path: string, options: { body?: Body; params?: Body }): Promise<Answer> => {
      calls.push({
        method: 'POST',
        path,
        body: options.body,
        params: options.params,
      });

      if (path.endsWith('/rotate'))
        return ok({ secret: 'nnz_new_secret', token: token('t1', 'Deck') });

      if (path.endsWith('/automation/tokens'))
        return ok({ secret: 'nnz_made_secret', token: token('t9', String(options.body?.name)) });

      if (path.endsWith('/pair-codes'))
        return ok({ code: 'ABCD-1234', expiresAt: '2026-10-18T12:00:00Z' });

      if (path.endsWith('/pair/device/pending'))
        return pendingAnswers.shift() ?? ok(device);

      if (path.endsWith('/pair/device/approve'))
        return approveAnswer;

      return ok(true);
    },
    DELETE: async (path: string, options: { params?: Body }): Promise<Answer> => {
      calls.push({
        method: 'DELETE',
        path,
        params: options.params,
      });

      return ok(true);
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  calls.length = 0;
  pendingAnswers = [];
  approveAnswer = ok(true);
  tokens = [token('t1', 'Deck'), token('t2', 'Old script', { revokedAt: '2026-09-01T00:00:00Z' })];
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

async function open(path = '/app/settings/api-devices'): Promise<void> {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/app/settings/api-devices', component: { template: '<div />' } }],
  });

  await router.push(path);

  mounted = mount(ApiDevicesView, {
    attachTo: document.body,
    global: { plugins: [i18n, router, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await settle();
}

const q = <T extends Element>(selector: string): T => document.body.querySelector<T>(selector) as T;

async function click(el: HTMLElement): Promise<void> {
  el.click();
  await settle();
}

async function type(el: HTMLInputElement, value: string): Promise<void> {
  el.value = value;
  el.dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
}

const callTo = (method: string, suffix: string): Call | undefined =>
  calls.find((call) => call.method === method && call.path.endsWith(suffix));

describe('API and devices', () => {
  it('lists each key with its secret prefix and state, and no actions on a revoked key', async () => {
    await open();

    const rows = [...document.body.querySelectorAll<HTMLElement>('[data-token-row]')];

    expect(rows.map((row) => row.dataset.state)).toEqual(['active', 'revoked']);
    expect(rows[0]?.textContent).toContain('nnz_t1');
    expect(rows[0]?.querySelector('[data-rotate]')).not.toBeNull();
    expect(rows[1]?.querySelector('[data-revoke]')).toBeNull();
  });

  it('says what each key may do in the words of the New key dialog, never as raw scope names', async () => {
    tokens = [
      token('t1', 'Deck', { scopes: ['invoke', 'read', 'events'] }),
      token('t2', 'Chat script', { scopes: ['read', 'chat'] }),
    ];

    await open();

    const allowed = [...document.body.querySelectorAll('[data-token-scopes]')].map((cell) => cell.textContent?.trim());

    expect(allowed).toEqual([
      'Start pipelines, chat commands and actions\u00a0· Read data\u00a0· Listen to events',
      'Read data\u00a0· Speak as the bot',
    ]);
  });

  it('says in the New key dialog that the start right also runs chat commands and actions', async () => {
    await open();
    await click(q('[data-new-token]'));

    expect(q('[data-field="scopes"]').textContent).toContain('Start pipelines, chat commands and actions');
  });

  it('says in the New key dialog that an empty end date still ends the key, and when at the latest', async () => {
    await open();
    await click(q('[data-new-token]'));

    const dialog = q('[data-dialog="create-token"]').textContent;

    expect(dialog).toContain('Leave empty and the key ends after one year.');
    expect(dialog).toContain('A key lasts two years at most.');
  });

  it('says why an expired key cannot be rotated, and still lets it be revoked', async () => {
    tokens = [token('t3', 'Old deck', { expiresAt: '2026-01-01T00:00:00Z' })];
    await open();

    const row = q<HTMLElement>('[data-token-row]');

    expect(row.dataset.state).toBe('expired');
    expect(row.querySelector('[data-rotate]')).toBeNull();
    expect(row.querySelector('[data-revoke]')).not.toBeNull();
    expect(row.textContent).toContain('An expired key cannot be rotated. Make a new key.');
  });

  it('on a phone stacks each key as a card with last used, ends and state as labeled lines and the actions at the end', async () => {
    await open();

    const row = document.body.querySelector<HTMLElement>('[data-token-row]')!;
    const labels = [...row.querySelectorAll('[data-cell-label]')].map((label) => label.textContent?.trim());
    const actions = row.querySelector<HTMLElement>('[data-stack=actions]')!;

    expect(row.className).toContain('max-md:flex-col');
    expect(labels).toHaveLength(4);
    expect(actions.querySelector('[data-revoke]')).not.toBeNull();
    expect(actions.querySelector('[data-rotate]')).not.toBeNull();
  });

  it('has no separate events card', async () => {
    await open();

    expect(document.body.querySelector('[data-panel="events"]')).toBeNull();
    expect(document.body.textContent).not.toContain('Events a key can listen to');
  });

  it('gives only a key with the listen scope an info button that lists the events with their descriptions', async () => {
    tokens = [
      token('t1', 'Deck'),
      token('t3', 'Listener', { scopes: ['read', 'events'] }),
    ];

    await open();

    const rows = [...document.body.querySelectorAll<HTMLElement>('[data-token-row]')];

    expect(rows[0]?.querySelector('[data-events-info]')).toBeNull();

    await click(rows[1]!.querySelector<HTMLElement>('[data-events-info]')!);

    const list = q('[data-event-row]');

    expect(list.textContent).toContain('song.changed');
    expect(list.textContent).toContain('The song changed.');
  });

  it('makes a key with the chosen name and scopes, then shows the secret once', async () => {
    await open();
    await click(q('[data-new-token]'));
    await type(q<HTMLInputElement>('[data-field="name"]'), 'Touch Portal');
    await click(q('[data-form-action]'));

    const sent = callTo('POST', '/automation/tokens');

    expect(sent?.body).toMatchObject({
      name: 'Touch Portal',
      scopes: ['invoke', 'read', 'events'],
      allowedPipelineIds: null,
      expiresAt: null,
    });

    expect(q('[data-secret]').textContent).toContain('nnz_made_secret');

    await click(q('[data-secret-done]'));

    expect(document.body.querySelector('[data-secret]')).toBeNull();
  });

  it('asks before it rotates, then posts the rotate and shows the new secret', async () => {
    await open();
    await click(q('[data-rotate]'));

    expect(callTo('POST', '/rotate')).toBeUndefined();

    await click(q('[data-confirm-action]'));

    expect(callTo('POST', '/rotate')?.params).toMatchObject({ path: { tokenId: 't1' } });
    expect(q('[data-secret]').textContent).toContain('nnz_new_secret');
  });

  it('asks before it revokes, then deletes that key and reads the list again', async () => {
    await open();
    await click(q('[data-revoke] [data-row-delete]'));

    expect(callTo('DELETE', '/tokens/{tokenId}')).toBeUndefined();

    const listReads = calls.filter((call) => call.path.endsWith('/automation/tokens')).length;

    await click(q('[data-confirm-action]'));

    expect(callTo('DELETE', '/tokens/{tokenId}')?.params).toMatchObject({ path: { tokenId: 't1' } });

    expect(calls.filter((call) => call.path.endsWith('/automation/tokens')).length).toBeGreaterThan(
      listReads,
    );
  });

  it('makes a pairing code for a named device and shows it', async () => {
    await open();
    await type(q<HTMLInputElement>('[data-field="device-label"]'), 'Stream Deck');
    await click(q('[data-mint]'));

    expect(callTo('POST', '/pair-codes')?.body).toEqual({ deviceLabel: 'Stream Deck', scopes: [] });
    expect(q('[data-pair-code]').textContent).toContain('ABCD-1234');
  });
});

describe('approving a device', () => {
  const codeField = (): HTMLInputElement => q<HTMLInputElement>('[data-field="user-code"]');
  const shownActions = (): (string | undefined)[] =>
    [...document.body.querySelectorAll('[data-device-action]')].map((row) => row.textContent?.trim());

  async function look(code = 'WXYZ-9876'): Promise<void> {
    await type(codeField(), code);
    await click(q('[data-look]'));
  }

  it('shows the device and what it may do before any approve is sent, then approves what was shown', async () => {
    await open();

    expect(q('[data-approve]')).toBeNull();

    await look();

    expect(callTo('POST', '/pair/device/pending')?.body).toEqual({ userCode: 'WXYZ-9876' });
    expect(q('[data-device]').textContent).toContain('The device calls itself "streamdeck: Office Deck"');
    expect(shownActions()).toEqual(['Start pipelines, chat commands and actions', 'Read data', 'Listen to events']);
    expect(q('[data-device-expires]').textContent).toContain(formatTime(device.expiresAt, 'timeSeconds', 'en'));
    expect(q('[data-device-chat]')).toBeNull();
    expect(q('[data-look]')).toBeNull();
    expect(callTo('POST', '/pair/device/approve')).toBeUndefined();

    await click(q('[data-approve]'));

    expect(callTo('POST', '/pair/device/approve')?.body).toEqual({
      userCode: 'WXYZ-9876',
      shownScopes: ['invoke', 'read', 'events'],
    });

    expect(q('[data-approved]')).not.toBeNull();
    expect(q('[data-device]')).toBeNull();
    expect(codeField().value).toBe('');
  });

  it('says in words that a device with chat access can write in chat', async () => {
    pendingAnswers = [ok({ ...device, scopes: ['read', 'chat'] })];
    await open();
    await look();

    expect(shownActions()).toEqual(['Read data', 'Speak as the bot']);
    expect(q('[data-device-chat]').textContent).toContain('This device can write messages in your chat as the bot.');
  });

  // Stoney 2026-11-17, on the bot's own unthemed approval page: "i am logged in, i can't click that button",
  // then "the ui is not matching the bot theme". The device's link now opens this page with its code.
  it('shows the actions straight away for a code from the device link, and never approves by itself', async () => {
    await open('/app/settings/api-devices?code=N5HTW55G');

    expect(codeField().value).toBe('N5HTW55G');
    expect(shownActions()).toEqual(['Start pipelines, chat commands and actions', 'Read data', 'Listen to events']);
    expect(callTo('POST', '/pair/device/approve')).toBeUndefined();

    await click(q('[data-approve]'));

    expect(callTo('POST', '/pair/device/approve')?.body).toEqual({
      userCode: 'N5HTW55G',
      shownScopes: ['invoke', 'read', 'events'],
    });
  });

  it('goes back to the code when it is changed, and when the person cancels', async () => {
    await open();
    await look();
    await type(codeField(), 'WXYZ-9875');

    expect(q('[data-device]')).toBeNull();
    expect(q('[data-look]')).not.toBeNull();

    await click(q('[data-look]'));
    await click(q('[data-cancel]'));

    expect(q('[data-device]')).toBeNull();
    expect(codeField().value).toBe('');
    expect(callTo('POST', '/pair/device/approve')).toBeUndefined();
  });

  it('drops the answer for a code that was changed while the bot looked it up', async () => {
    let answerNow: (answer: Answer) => void = () => undefined;

    pendingAnswers = [new Promise<Answer>((resolve) => {
      answerNow = resolve;
    })];

    await open();
    await look();
    await type(codeField(), 'OTHER-CODE');
    answerNow(ok(device));
    await settle();

    expect(q('[data-device]')).toBeNull();
    expect(q('[data-look]')).not.toBeNull();
  });

  it('says that a code is wrong or expired, on the look and on the approve', async () => {
    pendingAnswers = [wrongCode, ok(device)];
    approveAnswer = wrongCode;
    await open();
    await look();

    expect(q('[data-approve-error]').textContent).toContain('This code is wrong or expired.');
    expect(q('[data-approve-error]').textContent).not.toContain('Invalid or expired pairing code.');
    expect(q('[data-device]')).toBeNull();

    await click(q('[data-look]'));
    await click(q('[data-approve]'));

    expect(q('[data-approve-error]').textContent).toContain('This code is wrong or expired.');
    expect(q('[data-device]')).toBeNull();
    expect(q('[data-approved]')).toBeNull();
  });

  it('looks again and says why when the device asks for other actions than the ones shown', async () => {
    pendingAnswers = [ok(device), ok({ ...device, scopes: ['read', 'chat'] })];
    approveAnswer = refusedWith(409, 'PREVIEW_STALE', 'This device asks for other actions than the ones you saw.');
    await open();
    await look();
    await click(q('[data-approve]'));

    expect(q('[data-approve-error]').textContent).toContain('This device now asks for other actions than the ones you saw.');
    expect(shownActions()).toEqual(['Read data', 'Speak as the bot']);
    expect(q('[data-approved]')).toBeNull();

    approveAnswer = ok(true);
    await click(q('[data-approve]'));

    expect(calls.filter((call) => call.path.endsWith('/pair/device/approve')).at(-1)?.body).toEqual({
      userCode: 'WXYZ-9876',
      shownScopes: ['read', 'chat'],
    });

    expect(q('[data-approved]')).not.toBeNull();
    expect(q('[data-approve-error]')).toBeNull();
  });
});

describe('API and devices route', () => {
  it('opens the real page from the sidebar entry, not a coming-soon scaffold', async () => {
    const entry = settingsNav
      .flatMap((group) => group.entries)
      .find((item) => item.route === 'dashboard-settings-api-devices');
    const record = dashboardSettingsRoutes.find((route) => route.name === 'dashboard-settings-api-devices');
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [{ ...record!, path: `/app/${record!.path}` }],
    });
    const loaded = await (record!.component as () => Promise<{ default: unknown }>)();

    expect(entry).toBeDefined();
    expect(router.resolve({ name: 'dashboard-settings-api-devices' }).path).toBe('/app/settings/api-devices');

    expect(record?.meta).toEqual({
      navMode: 'settings',
      action: 'automation:tokens:read',
      titleKey: 'frame.nav.settingsPages.apiDevices',
    });

    expect(loaded.default).toBe(ApiDevicesView);
  });
});
