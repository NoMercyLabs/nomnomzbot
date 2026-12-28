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
import { ref } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import { i18n } from '@/i18n';

import ScriptDetail from '../components/ScriptDetail.vue';
import en from '../i18n/en.json';

type Options = {
  params?: { path?: Record<string, unknown> };
  body?: unknown;
};
type Call = {
  method: string;
  path: string;
  body: unknown;
};

const text = (value: string): { key: string; text: string } => ({ key: `t.${value}`, text: value });

const FIELDS = [
  {
    key: 'greeting',
    label: text('Greeting'),
    type: 'text',
    group: text('Chat'),
    default: 'Hello',
  },
  {
    key: 'cooldown',
    label: text('Cooldown seconds'),
    type: 'number',
    group: text('Chat'),
    default: 30,
    min: 5,
    max: 600,
  },
  {
    key: 'mode',
    label: text('Mode'),
    type: 'select',
    group: text('Chat'),
    default: 'loud',
    options: [
      { value: 'loud', label: text('Loud') },
      { value: 'quiet', label: text('Quiet') },
    ],
  },
] as const satisfies readonly Record<string, unknown>[];

const state = vi.hoisted(() => ({
  calls: [] as Call[],
  fields: [] as readonly Record<string, unknown>[],
  values: {} as Record<string, unknown>,
  refusal: null as string | null,
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string) => {
      state.calls.push({
        method: 'GET',
        path,
        body: undefined,
      });

      if (path.endsWith('/blast-radius'))
        return {
          data: { data: {
            categories: [],
            isMinimum: false,
            totalReferences: 0,
          } },
          response: { status: 200, ok: true },
        };

      if (path.endsWith('/test-triggers'))
        return { data: { data: [] }, response: { status: 200, ok: true } };

      if (path.endsWith('/code-scripts/plan'))
        return { data: { data: { includesScripts: true } }, response: { status: 200, ok: true } };

      return {
        data: {
          data: {
            id: 's1',
            name: 'Greeter',
            description: 'Greets chat',
            isEnabled: true,
            language: 'typescript',
            currentVersionId: 'v1',
            currentVersion: {
              version: 1,
              declaredCapabilities: [],
              sourceCode: 'NomNomz.chat.send("hi")',
              validationStatus: 'Valid',
              validationErrors: [],
            },
            createdAt: '2026-01-01T10:00:00Z',
            updatedAt: '2026-01-01T10:00:00Z',
            settingsFields: state.fields,
            settingsValues: state.values,
          },
        },
        response: { status: 200, ok: true },
      };
    },
    PUT: async (path: string, options?: Options) => {
      state.calls.push({
        method: 'PUT',
        path,
        body: options?.body,
      });

      if (state.refusal !== null)
        return {
          error: { status: 400, detail: state.refusal },
          response: { status: 400, ok: false },
        };

      const body = options?.body as { values: Record<string, unknown> };

      state.values = body.values;

      return { data: { data: null }, response: { status: 200, ok: true } };
    },
  },
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => key === 'code:script:author',
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('@/components/code-editor/CodeEditorWindow.vue', async () => {
  const { defineComponent: define } = await import('vue');

  return { default: define({ name: 'CodeEditor', template: '<div />' }) };
});

let mounted: VueWrapper | null = null;

beforeEach(() => {
  state.calls = [];
  state.fields = FIELDS;

  state.values = {
    greeting: 'Welcome',
    cooldown: 45,
    mode: 'quiet',
  };

  state.refusal = null;
  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function open(): Promise<void> {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/', component: { template: '<div />' } }],
  });

  await router.push('/');

  mounted = mount(ScriptDetail, {
    props: { scriptId: 's1' },
    attachTo: document.body,
    global: { plugins: [i18n, router, [VueQueryPlugin, { queryClient }]] },
  });

  await flushPromises();
}

const settings = (): HTMLElement | null =>
  document.body.querySelector<HTMLElement>('[data-slot="script-settings"]');
const row = (key: string): HTMLElement =>
  settings()!.querySelector<HTMLElement>(`[data-setting="${key}"]`)!;
const input = (key: string): HTMLInputElement => row(key).querySelector('input')!;
const saveButton = (): HTMLButtonElement => settings()!.querySelector<HTMLButtonElement>('[data-editor-save]')!;
const puts = (): Call[] => state.calls.filter((call) => call.method === 'PUT');

async function type(key: string, value: string): Promise<void> {
  const field = input(key);

  field.value = value;
  field.dispatchEvent(new Event('input', { bubbles: true }));
  field.dispatchEvent(new Event('change', { bubbles: true }));
  await flushPromises();
}

describe('the script page builds its settings form from the script declaration', () => {
  it('shows one control per declared field, filled with the saved value', async () => {
    await open();

    expect(settings()!.textContent).toContain('Greeting');
    expect(input('greeting').value).toBe('Welcome');
    expect(input('cooldown').value).toBe('45');
    expect(input('cooldown').min).toBe('5');
    expect(input('cooldown').max).toBe('600');
    expect(row('mode').textContent).toContain('Quiet');
  });

  it('Save sends every value with the changed one in the PUT body, then reads the script again', async () => {
    await open();
    expect(saveButton().disabled).toBe(true);

    await type('greeting', 'Hi there');
    expect(saveButton().disabled).toBe(false);

    const readsBefore = state.calls.filter((call) => call.method === 'GET').length;

    saveButton().click();
    await flushPromises();

    expect(puts()).toEqual([
      {
        method: 'PUT',
        path: '/api/v{version}/code-scripts/{id}/settings',
        body: { values: {
          greeting: 'Hi there',
          cooldown: 45,
          mode: 'quiet',
        } },
      },
    ]);

    expect(state.calls.filter((call) => call.method === 'GET').length).toBeGreaterThan(readsBefore);
    expect(input('greeting').value).toBe('Hi there');
    expect(saveButton().disabled).toBe(true);
    expect(settings()!.textContent).toContain(en.dashboard.scripts.detail.settings.saved);
  });

  it('shows the reason the server gave and keeps the change when the save is refused', async () => {
    state.refusal = 'Cooldown seconds must be between 5 and 600';
    await open();

    await type('cooldown', '9999');
    saveButton().click();
    await flushPromises();

    expect(puts()).toHaveLength(1);
    expect(settings()!.textContent).toContain(en.dashboard.scripts.detail.settings.failed);
    expect(settings()!.textContent).toContain('Cooldown seconds must be between 5 and 600');
    expect(saveButton().disabled).toBe(false);
  });

  it('shows no settings section for a script that declares no fields', async () => {
    state.fields = [];
    state.values = {};
    await open();

    expect(settings()).toBeNull();
  });
});
