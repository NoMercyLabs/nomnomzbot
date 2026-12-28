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
import { createPinia, setActivePinia, type Pinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import { i18n } from '@/i18n';

import en from '../i18n/en.json';
import TtsView from '../TtsView.vue';

type Rule = {
  id: string;
  phrase: string;
  replacement: string;
  matchKind: string;
  ipa?: string | null;
};

type Sent = {
  method: string;
  path: string;
  entryId: string | undefined;
  body: Omit<Rule, 'id'> | undefined;
};

type Init = {
  params?: { path?: { entryId?: string } };
  body: Omit<Rule, 'id'>;
};

const sent: Sent[] = [];
let rules: Rule[] = [];
let voiceId: string | null = null;
let refuseWith: number | null = null;
let keys: string[] = [];

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: (key: string): boolean => keys.includes(key) }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

function write(method: string) {
  return async (path: string, init: Init): Promise<unknown> => {
    const entryId = init.params?.path?.entryId;

    sent.push({
      method,
      path,
      entryId,
      body: init.body,
    });

    if (refuseWith !== null) {
      return {
        data: undefined,
        error: { detail: 'That rule exists.' },
        response: { status: refuseWith, ok: false },
      };
    }

    if (path.endsWith('/tts/lexicon')) {
      rules = [...rules, { id: 'e-new', ...init.body }];
    }

    if (method === 'PUT') {
      rules = rules.map((rule) =>
        rule.id === entryId
          ? { id: rule.id, ...init.body }
          : rule);
    }

    if (method === 'DELETE') {
      rules = rules.filter((rule) => rule.id !== entryId);
    }

    return { data: { data: null }, response: { status: 200, ok: true } };
  };
}

function read(path: string): unknown {
  if (path.endsWith('/tts/lexicon'))
    return rules;

  return path.endsWith('/tts/config')
    ? {
        isEnabled: true,
        defaultProvider: 'edge',
        defaultVoiceId: voiceId,
      }
    : null;
}

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string): Promise<unknown> => ({
      data: { data: read(path) },
      response: { status: 200, ok: true },
    }),
    POST: (path: string, init: Init) => write('POST')(path, init),
    PUT: (path: string, init: Init) => write('PUT')(path, init),
    DELETE: (path: string, init: Init) => write('DELETE')(path, init),
  },
}));

let mounted: VueWrapper | null = null;
let pinia: Pinia;

beforeEach(() => {
  localStorage.clear();
  sent.length = 0;
  refuseWith = null;
  voiceId = null;
  keys = ['tts:config:read', 'tts:config:write', 'tts:voice:test'];

  rules = [
    {
      id: 'e1',
      phrase: 'gg',
      replacement: 'good game',
      matchKind: 'word',
    },
    {
      id: 'e2',
      phrase: 'brb',
      replacement: 'be right back',
      matchKind: 'exact',
    },
  ];

  pinia = createPinia();
  setActivePinia(pinia);
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function settle(): Promise<void> {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 20));
  await flushPromises();
}

async function open(rule = ''): Promise<void> {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/app/tts',
        name: 'dashboard-tts',
        component: { template: '<div />' },
      },
    ],
  });

  await router.push(`/app/tts?view=pronunciation${rule}`);

  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  mounted = mount(TtsView, {
    attachTo: document.body,
    global: { plugins: [i18n, pinia, router, [VueQueryPlugin, { queryClient }]] },
  });

  await settle();
}

const find = <T extends HTMLElement = HTMLElement>(selector: string): T | null =>
  document.body.querySelector<T>(selector);

const names = (): (string | undefined)[] =>
  [...document.body.querySelectorAll<HTMLElement>('[data-lexicon-row]')].map(
    (row) => row.dataset.lexiconName,
  );

async function type(selector: string, value: string): Promise<void> {
  const input = find<HTMLInputElement>(selector)!;

  input.value = value;
  input.dispatchEvent(new Event('input', { bubbles: true }));
  await flushPromises();
}

async function click(selector: string): Promise<void> {
  find(selector)!.click();
  await settle();
}

describe('Pronunciation rules', () => {
  it('has a sort, a search and rows without buttons, like Commands', async () => {
    await open();

    expect(find('[data-list-sort]')).not.toBeNull();
    expect(names()).toEqual(['brb', 'gg']);
    expect(find('[data-lexicon-row]')!.parentElement!.querySelectorAll('button')).toHaveLength(1);
    expect(find('[data-lexicon-name="gg"]')!.textContent).toContain('good game · Whole word, any case');

    await type('[data-slot="panel-card"] header input', 'good');

    expect(names()).toEqual(['gg']);
  });

  it('adds a rule with its exact sound, posts it and lists it', async () => {
    await open();
    await click('[data-lexicon-add]');

    await click('[data-form-action]');

    expect(sent).toHaveLength(0);
    expect(find('[data-slot="field-error"]')!.textContent.trim()).toBe('Fill this in.');
    expect(find<HTMLInputElement>('#lexicon-phrase')!.maxLength).toBe(100);
    expect(find<HTMLInputElement>('#lexicon-replacement')!.maxLength).toBe(200);

    await type('#lexicon-phrase', 'Vue');
    await type('#lexicon-replacement', 'View');
    await type('#lexicon-ipa', ' vjuː ');
    await click('[data-form-action]');

    expect(sent).toHaveLength(1);

    expect(sent[0]).toMatchObject({
      method: 'POST',
      body: {
        phrase: 'Vue',
        replacement: 'View',
        matchKind: 'word',
        ipa: 'vjuː',
      },
    });

    expect(find('[data-lexicon-dialog]')).toBeNull();
    expect(find('[data-lexicon-name="Vue"]')!.textContent).toContain('vjuː');
  });

  it('edits the open rule: a PUT to its id, then the new text in the list', async () => {
    await open();
    await click('[data-lexicon-name="gg"]');

    expect(find<HTMLInputElement>('#lexicon-edit-phrase')!.value).toBe('gg');

    await type('#lexicon-edit-replacement', 'great game');
    await click('[data-editor-save]');

    expect(sent).toEqual([
      {
        method: 'PUT',
        path: '/api/v{version}/channels/{channelId}/tts/lexicon/{entryId}',
        entryId: 'e1',
        body: {
          phrase: 'gg',
          replacement: 'great game',
          matchKind: 'word',
          ipa: null,
        },
      },
    ]);

    expect(find('[data-lexicon-name="gg"]')!.textContent).toContain('great game');
  });

  it('keeps the typed text and names the duplicate when the bot refuses the save', async () => {
    refuseWith = 409;
    await open('&lexicon=e1');
    await type('#lexicon-edit-replacement', 'great game');
    await click('[data-editor-save]');

    expect(find('[data-lexicon-editor]')!.textContent).toContain(en.dashboard.tts.lexicon.duplicate);
    expect(find<HTMLInputElement>('#lexicon-edit-replacement')!.value).toBe('great game');
    expect(find('[data-lexicon-name="gg"]')!.textContent).toContain('good game');
  });

  it('refuses a rule without a replacement and sends nothing', async () => {
    await open('&lexicon=e1');
    await type('#lexicon-edit-replacement', ' ');
    await click('[data-editor-save]');

    expect(sent).toEqual([]);

    const field = find('#lexicon-edit-replacement')!.closest('[data-slot="field"]');

    expect(field?.querySelector('[data-slot="field-error"]')?.textContent?.trim()).toBe('Fill this in.');
  });

  it('deletes a rule only after the confirm', async () => {
    await open('&lexicon=e1');
    await click('[data-editor-delete]');
    expect(sent).toEqual([]);

    await click('[data-confirm-action]');

    expect(sent[0]).toMatchObject({ method: 'DELETE', entryId: 'e1' });
    expect(names()).toEqual(['brb']);
  });

  it('plays the open rule in the channel voice, and offers no play without a known voice', async () => {
    voiceId = 'en-US-AriaNeural';
    await open('&lexicon=e1');
    await click('[aria-label="Hear the rule for gg"]');

    const test = sent.find((call) => call.path.endsWith('/tts/test'));

    expect(test?.body).toEqual({ text: 'gg', voiceId: 'en-US-AriaNeural' });

    mounted?.unmount();
    voiceId = null;
    await open('&lexicon=e1');

    expect(find('[data-lexicon-editor]')).not.toBeNull();
    expect(find('[aria-label="Hear the rule for gg"]')).toBeNull();
  });

  it('shows the rules without add, save or delete to a person who may only read', async () => {
    keys = ['tts:config:read'];
    await open('&lexicon=e1');

    expect(names()).toHaveLength(2);
    expect(find('[data-lexicon-editor]')).not.toBeNull();
    expect(find('[data-lexicon-add], [data-editor-save], [data-editor-delete]')).toBeNull();
  });
});
