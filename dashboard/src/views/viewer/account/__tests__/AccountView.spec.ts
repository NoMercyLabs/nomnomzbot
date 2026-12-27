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
import { createMemoryHistory, createRouter, type Router } from 'vue-router';

import { Select } from '@/components/ui/select';
import { i18n } from '@/i18n';

import componentWords from '../../components/i18n/en.json';
import AccountView from '../AccountView.vue';
import en from '../i18n/en.json';

type Options = { params?: { path?: Record<string, string> }; body?: unknown };
type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};
type Sent = {
  method: string;
  path: string;
  params: Record<string, string>;
  body: unknown;
};

const sent: Sent[] = [];
let answers: Record<string, () => Answer> = {};

const ok = (data: unknown, extra: Record<string, unknown> = {}): Answer => ({
  data: { data, ...extra },
  response: { status: 200, ok: true },
});
const refused = (status: number): Answer => ({
  error: { status: 'error' },
  response: { status, ok: false },
});

function answer(method: string, path: string, options?: Options): Answer {
  sent.push({
    method,
    path,
    params: options?.params?.path ?? {},
    body: options?.body,
  });

  const match = Object.keys(answers).find((key) => {
    const [first, rest] = key.split(' ');

    return rest === undefined
      ? path.endsWith(key)
      : first === method && path.endsWith(rest);
  });

  return match
    ? answers[match]!()
    : refused(404);
}

vi.mock('@/realtime/useViewerMusicLive', () => ({ useViewerMusicLive: () => undefined }));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: vi.fn<(path: string, options?: Options) => Promise<Answer>>(async (path, options) =>
      answer('GET', path, options)),
    PUT: vi.fn<(path: string, options?: Options) => Promise<Answer>>(async (path, options) =>
      answer('PUT', path, options)),
    DELETE: vi.fn<(path: string, options?: Options) => Promise<Answer>>(async (path, options) =>
      answer('DELETE', path, options)),
    POST: vi.fn<(path: string, options?: Options) => Promise<Answer>>(async (path, options) =>
      answer('POST', path, options)),
  },
}));

const identity = (id: string, provider: string, isPrimary: boolean) => ({
  id,
  provider,
  providerUserId: `${provider}-1`,
  providerUsername: `${provider}_user`,
  providerDisplayName: `${provider} name`,
  isPrimary,
  linkedAt: '2026-03-04T10:00:00Z',
});

const voice = (id: string, displayName: string) => ({
  id,
  name: id,
  displayName,
  locale: 'en-US',
  gender: 'female',
  provider: 'azure',
  isDefault: false,
  styles: [],
  tags: [],
});

let myPronoun = {
  pronounId: 1,
  altPronounId: null as number | null,
  manualOverride: true,
};
let identities = [identity('i-1', 'twitch', true), identity('i-2', 'kick', false)];
let myVoice: { userId: string; voiceId: string } | null = null;

function freshAnswers(): Record<string, () => Answer> {
  return {
    '/public/sr/by-channel/{channelName}': () =>
      ok({
        broadcasterId: 'chan-1',
        channelName: 'Stoney_Eagle',
        enabledProviders: [],
      }),
    'GET /pronouns/catalog': () =>
      ok([
        {
          id: 1,
          name: 'he/him',
          subject: 'he',
          object: 'him',
        },
        {
          id: 2,
          name: 'she/her',
          subject: 'she',
          object: 'her',
        },
      ]),
    'GET /pronouns/me': () => ok(myPronoun),
    'PUT /pronouns/me': () => {
      const last = sent.at(-1)!.body as { pronounId?: number };

      myPronoun = { ...myPronoun, pronounId: last.pronounId ?? myPronoun.pronounId };

      return ok(myPronoun);
    },
    'GET /auth/identities': () => ok(identities),
    'DELETE /auth/identities/{identityId}': () => {
      const id = sent.at(-1)!.params.identityId;

      identities = identities.filter((row) => row.id !== id);

      return ok({});
    },
    'POST /auth/identities/{identityId}/primary': () => ok({}),
    'GET /auth/providers': () =>
      ok([{
        key: 'youtube',
        displayName: 'YouTube',
        enabled: true,
      }]),
    'POST /auth/identities/{provider}/link': () =>
      ok({
        deviceCode: 'dev-1',
        userCode: 'ABCD-EFGH',
        verificationUri: 'https://youtube.example/activate',
        interval: 5,
      }),
    '/community/me/standing': () => ok({ standing: 'Subscriber', levelValue: 1 }),
    'GET /tts/me/voice': () => ok(myVoice),
    'PUT /tts/me/voice': () => {
      myVoice = { userId: 'u-1', voiceId: (sent.at(-1)!.body as { voiceId: string }).voiceId };

      return ok(myVoice);
    },
    'DELETE /tts/me/voice': () => {
      myVoice = null;

      return ok({});
    },
    'GET /tts/me/voices': () =>
      ok([voice('v-1', 'Aria'), voice('v-2', 'Guy')], { hasMore: false, total: 2 }),
  };
}

async function mountPage(): Promise<VueWrapper> {
  i18n.global.mergeLocaleMessage('en', en);
  i18n.global.mergeLocaleMessage('en', componentWords);
  const router: Router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/me/:channel/me', component: AccountView },
      {
        path: '/app/settings/your-data',
        name: 'dashboard-settings-your-data',
        component: AccountView,
      },
    ],
  });
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  await router.push('/me/stoney_eagle/me');
  const wrapper: VueWrapper = mount(AccountView, {
    attachTo: document.body,
    global: { plugins: [router, createPinia(), [VueQueryPlugin, { queryClient }], i18n] },
  });

  await flushPromises();

  return wrapper;
}

beforeEach(() => {
  sent.length = 0;
  answers = freshAnswers();

  myPronoun = {
    pronounId: 1,
    altPronounId: null,
    manualOverride: true,
  };

  identities = [identity('i-1', 'twitch', true), identity('i-2', 'kick', false)];
  myVoice = null;
});

afterEach(() => {
  document.body.innerHTML = '';
  vi.clearAllMocks();
});

describe('the viewer account page', () => {
  it('draws through the one viewer page, with the standing as its status', async () => {
    const wrapper = await mountPage();
    const page = wrapper.find('[data-slot="viewer-page"]');

    expect(page.exists()).toBe(true);
    expect(page.find('h1').text()).toBe('You in Stoney_Eagle');
    expect(page.find('[data-slot="viewer-page-status"] [data-viewer-standing]').exists()).toBe(true);
  });

  it('lines the pronoun fields up with their panel title', async () => {
    const wrapper = await mountPage();
    const panel = wrapper.find('[data-viewer-pronouns]');

    expect(panel.find('header').classes()).toContain('px-4');
    expect(panel.find('header + div').classes()).toContain('p-4');
  });

  it('sends the picked pronoun in the PUT body and shows the saved pronoun after', async () => {
    const wrapper = await mountPage();
    const primary = wrapper.get('[data-viewer-pronouns]').findAllComponents(Select)[0]!;

    expect(primary.props('modelValue')).toBe('1');

    primary.vm.$emit('update:modelValue', '2');
    await flushPromises();

    const put = sent.find((call) => call.method === 'PUT' && call.path.endsWith('/pronouns/me'));

    expect(put?.body).toEqual({ pronounId: 2 });
    expect(wrapper.get('[data-viewer-pronouns]').findAllComponents(Select)[0]!.props('modelValue')).toBe('2');
  });

  it('asks before an unlink, then removes the row once the bot accepts', async () => {
    const wrapper = await mountPage();

    expect(wrapper.findAll('[data-viewer-account-row]')).toHaveLength(2);

    await wrapper.get('[data-unlink]').trigger('click');
    await flushPromises();

    expect(sent.some((call) => call.method === 'DELETE')).toBe(false);
    expect(document.body.textContent).toContain('Unlink kick name?');

    const confirm = Array.from(document.body.querySelectorAll('button')).find(
      (button) => button.textContent?.trim() === 'Unlink' && button.closest('[role="alertdialog"]'),
    );

    confirm!.click();
    await flushPromises();

    expect(sent.find((call) => call.method === 'DELETE')?.params.identityId).toBe('i-2');
    expect(wrapper.findAll('[data-viewer-account-row]')).toHaveLength(1);
    expect(wrapper.get('[data-viewer-accounts]').text()).not.toContain('kick name');
  });

  it('draws each linked account through the connection row, with the provider, the account and quiet buttons', async () => {
    const wrapper = await mountPage();
    const rows = wrapper.findAll('[data-viewer-account-row]');

    expect(rows).toHaveLength(2);
    expect(rows.every((item) => item.attributes('data-slot') === 'connection-row')).toBe(true);
    expect(rows.every((item) => item.attributes('data-state') === 'connected')).toBe(true);
    expect(rows[0]!.get('[data-slot="status-badge"]').attributes('data-tone')).toBe('ok');
    expect(rows[1]!.get('[data-slot="connection-account"]').text()).toContain('kick name');
    expect(rows[1]!.get('[data-unlink]').attributes('data-variant')).toBe('outline');
    expect(rows[0]!.find('[data-unlink]').exists()).toBe(false);
  });

  it('lists the main sign-in first, then the other accounts by provider name', async () => {
    identities = [identity('i-3', 'youtube', false), identity('i-2', 'kick', false), identity('i-1', 'twitch', true)];
    const wrapper = await mountPage();
    const rows = wrapper.findAll('[data-viewer-account-row]');

    expect(rows.map((item) => item.get('[data-slot="connection-account"]').text())).toEqual([
      expect.stringContaining('twitch name'),
      expect.stringContaining('kick name'),
      expect.stringContaining('youtube name'),
    ]);
  });

  it('makes another linked account the main sign-in', async () => {
    const wrapper = await mountPage();

    await wrapper.get('[data-make-main]').trigger('click');
    await flushPromises();

    const post = sent.find((call) => call.method === 'POST');

    expect(post?.path.endsWith('/auth/identities/{identityId}/primary')).toBe(true);
    expect(post?.params.identityId).toBe('i-2');
  });

  it('starts a link for a provider that is not linked yet and shows the code to enter', async () => {
    const wrapper = await mountPage();

    await wrapper.get('[data-link-provider="youtube"]').trigger('click');
    await flushPromises();

    expect(sent.find((call) => call.method === 'POST')?.params.provider).toBe('youtube');
    expect(wrapper.get('[data-link-code]').text()).toContain('ABCD-EFGH');
  });

  it('shows the standing by name and never the level number', async () => {
    const wrapper = await mountPage();
    const text = wrapper.get('[data-viewer-standing]').text();

    expect(text).toContain('Twitch subscriber');
    expect(text).not.toMatch(/\d/);
  });

  it('puts the picked voice in the own-voice PUT, then shows it as the voice in use', async () => {
    const wrapper = await mountPage();

    expect(wrapper.get('[data-channel-voice]').text()).toContain('channel voice');

    await wrapper.findAll('[data-voice-use]')[1]!.trigger('click');
    await flushPromises();

    const put = sent.find((call) => call.method === 'PUT' && call.path.endsWith('/tts/me/voice'));

    expect(put?.body).toEqual({ voiceId: 'v-2' });
    expect(put?.params.channelId).toBe('chan-1');
    expect(sent.some((call) => call.path.endsWith('/tts/config'))).toBe(false);
    expect(sent.filter((call) => call.method !== 'GET').map((call) => call.path)).toEqual([put?.path]);
    expect(wrapper.findAll('[data-voice-row]')[0]!.text()).toContain('Your voice');
  });

  it('lists the voice in use first so it never hides below the search results', async () => {
    myVoice = { userId: 'u-1', voiceId: 'v-2' };
    const wrapper = await mountPage();
    const rows = wrapper.findAll('[data-voice-row]');

    expect(rows[0]!.text()).toContain('Guy');
    expect(rows[0]!.text()).toContain('Your voice');
    expect(rows[1]!.text()).toContain('Aria');
  });

  it('goes back to the channel voice when the person resets their own', async () => {
    myVoice = { userId: 'u-1', voiceId: 'v-1' };
    const wrapper = await mountPage();

    await wrapper.get('[data-voice-reset]').trigger('click');
    await flushPromises();

    expect(sent.some((call) => call.method === 'DELETE' && call.path.endsWith('/tts/me/voice'))).toBe(true);
    expect(wrapper.find('[data-voice-reset]').exists()).toBe(false);
  });

  it('never claims no pronoun is picked when the own pronouns did not load', async () => {
    answers['GET /pronouns/me'] = () => refused(500);
    const wrapper = await mountPage();
    const panel = wrapper.get('[data-viewer-pronouns]');

    expect(panel.find('[data-field-primary]').exists()).toBe(false);

    answers['GET /pronouns/me'] = () => ok(myPronoun);
    await panel.get('[data-slot="panel-error"] button').trigger('click');
    await flushPromises();

    expect(panel.findAllComponents(Select)[0]!.props('modelValue')).toBe('1');
  });

  it('says why the voices are missing when the bot refuses the catalog', async () => {
    answers['GET /tts/me/voices'] = () => ({
      error: { status: 'error', code: 'FEATURE_DISABLED' },
      response: { status: 403, ok: false },
    });

    const wrapper = await mountPage();

    expect(wrapper.get('[data-viewer-voice]').text()).toContain('has not turned on voice choice');
  });
});
