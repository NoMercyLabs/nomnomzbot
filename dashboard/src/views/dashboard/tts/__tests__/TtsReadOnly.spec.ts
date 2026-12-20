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
import { createMemoryHistory, createRouter, type Router } from 'vue-router';

import { laptopWidth, setWidth } from '@/__tests__/viewport';
import { i18n } from '@/i18n';

import en from '../i18n/en.json';
import TtsView from '../TtsView.vue';

const held = vi.hoisted(() => ({
  keys: [] as string[],
  sent: [] as string[],
}));

const answers = vi.hoisted(() => ({
  '/tts/config/options': {
    providers: ['edge'],
    modes: ['all'],
    minPermissions: ['everyone'],
    maxCharactersLimit: 500,
    cooldownSecondsDefault: 5,
    cooldownSecondsMax: 60,
  },
  '/tts/config': {
    isEnabled: true,
    mode: 'all',
    defaultProvider: 'edge',
    defaultVoiceId: 'v1',
    maxCharacters: 200,
    minPermission: 'everyone',
    skipBotMessages: true,
    readUsernames: false,
    profanityCensorEnabled: true,
    modApprovalRequired: false,
    viewerVoiceSelfServiceEnabled: false,
    hasAzureByokKey: false,
    hasElevenLabsByokKey: false,
    followsPlatformDefaultVoice: false,
    cooldownSeconds: 5,
    providerBudgets: [],
    fallbackProviders: [],
  },
  '/tts/lexicon': [
    {
      id: '01JMADEUPLEXICONENTRY00001',
      phrase: 'nomnomz',
      replacement: 'nom noms',
      matchKind: 'word',
    },
  ],
  '/tts/name-pronunciation': null,
}) as const);

function answerFor(path: string): unknown {
  const found = Object.entries(answers).find(([suffix]) => path.endsWith(suffix));

  return found?.[1] ?? null;
}

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => held.keys.includes(key),
  }),
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string) => ({
      data: { data: answerFor(path) },
      response: { status: 200, ok: true },
    }),
    PUT: async (path: string) => sent('PUT', path),
    POST: async (path: string) => sent('POST', path),
    DELETE: async (path: string) => sent('DELETE', path),
  },
}));

function sent(method: string, path: string): unknown {
  held.sent.push(`${method} ${path}`);

  return { data: { data: null }, response: { status: 200, ok: true } };
}

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;
let pinia: Pinia;

beforeEach(() => {
  held.sent.length = 0;
  setWidth(laptopWidth);
  pinia = createPinia();
  setActivePinia(pinia);
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function open(view: string, keys: string[]): Promise<void> {
  held.keys = keys;

  const blank = { template: '<div />' };
  const router: Router = createRouter({
    history: createMemoryHistory(),
    routes: [{
      path: '/app/tts',
      name: 'dashboard-tts',
      component: blank,
    }],
  });

  await router.push(`/app/tts?view=${view}`);

  mounted = mount(TtsView, {
    attachTo: document.body,
    global: {
      plugins: [
        i18n,
        pinia,
        router,
        [
          VueQueryPlugin,
          { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) },
        ],
      ],
    },
  });

  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
}

const isOff = (control: HTMLElement): boolean =>
  control.matches(':disabled') || control.getAttribute('aria-disabled') === 'true';

const scope = (): HTMLFieldSetElement | null =>
  document.body.querySelector<HTMLFieldSetElement>('[data-slot="read-only-scope"]');

describe('TtsView voices tab', () => {
  it('shows the read-only note and no locking scope without the write key', async () => {
    await open('voices', ['tts:voice:read']);

    expect(document.body.querySelector('[data-tts-readonly-note]')?.textContent).toContain(
      'write permission',
    );

    expect(scope()).toBeNull();
  });

  it('shows no note with the write key', async () => {
    await open('voices', ['tts:voice:read', 'tts:config:write']);

    expect(document.body.querySelector('[data-tts-readonly-note]')).toBeNull();
  });
});

describe.each(['rules', 'pronunciation'])('TtsView %s tab write scope', (view) => {
  it('locks the controls and says why when the write key is missing', async () => {
    await open(view, ['tts:config:read']);

    expect(scope()?.disabled).toBe(true);

    expect(document.body.querySelector('[data-tts-readonly-note]')?.textContent).toContain(
      'write permission',
    );
  });

  it('switches every control in the scope off and sends nothing when one is pressed', async () => {
    await open(view, ['tts:config:read']);

    const controls = Array.from(
      scope()!.querySelectorAll<HTMLElement>(
        'button, input, select, textarea, [role="switch"], [role="slider"], [role="combobox"]',
      ),
    ).filter((control) => control.closest('[data-voice-play]') === null);

    const on = controls.filter((control) => !isOff(control));

    expect(controls.length).toBeGreaterThan(0);
    expect(on.map((control) => control.outerHTML)).toEqual([]);

    controls.forEach((control) => control.click());
    await flushPromises();

    expect(held.sent).toEqual([]);
  });

  it('leaves the controls enabled and shows no note with the write key', async () => {
    await open(view, ['tts:config:read', 'tts:config:write']);

    expect(scope()?.disabled).toBe(false);
    expect(document.body.querySelector('[data-tts-readonly-note]')).toBeNull();
  });
});
