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
import { createMemoryHistory, createRouter } from 'vue-router';

import { chooseOption } from '@/__tests__/chooseOption';
import { pickPerson } from '@/__tests__/choosePerson';
import { fieldErrors,fieldLabels, unlinkedLabels } from '@/__tests__/fieldLinks';
import { queryClient } from '@/api/queryClient';
import { i18n } from '@/i18n';

import AdminFeatureFlagsView from '../AdminFeatureFlagsView.vue';
import en from '../i18n/en.json';
import nl from '../i18n/nl.json';
import { dashboardAdminFeatureFlagsRoute } from '../route';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};

type Call = {
  path: string;
  body?: Record<string, unknown>;
  params?: Record<string, unknown>;
};

const puts: Call[] = [];
const deletes: Call[] = [];
const reads: string[] = [];
const previews: Call['params'][] = [];
let refused: boolean = false;

const flags = [
  {
    key: 'beta-widgets',
    description: 'New widget runtime',
    isEnabledGlobally: false,
    rolloutPercentage: 25,
    minTierKey: 'pro',
    requiresConsent: null,
    deploymentMode: 'saas',
  },
  {
    key: 'dark-launch',
    description: null,
    isEnabledGlobally: true,
    rolloutPercentage: 100,
    minTierKey: null,
    requiresConsent: null,
    deploymentMode: null,
  },
];

const overrides = [
  {
    flagKey: 'beta-widgets',
    broadcasterId: '01J0000000000000000000000A',
    channelName: 'kitte',
    isEnabled: true,
    reason: 'beta tester',
    expiresAt: null,
    updatedAt: '2026-10-17T10:00:00Z',
  },
];

const geennoob = {
  userId: 'u2',
  displayName: 'geennoob',
  login: 'geennoob',
  platforms: ['twitch'],
  channels: [{
    broadcasterId: '01J0000000000000000000000B',
    name: 'geennoob',
    status: 'active',
    provider: 'twitch',
  }],
};

const loadedFlags: Answer = { data: { status: 'ok', data: flags }, response: { status: 200, ok: true } };
let flagsRead: Answer = loadedFlags;

const blast ={ tenantsAffected: 12, sampleChannelNames: ['kitte', 'geennoob'] };

// The signed-in admin holds every platform key unless a case takes them away.
const keys = vi.hoisted(() => ({ held: true }));

vi.mock('@/composables/usePlatformCan', () => ({
  usePlatformCan: () => ({ known: { value: true }, can: () => keys.held }),
}));

vi.mock('vue-sonner', () => ({
  toast: { success: vi.fn<() => void>(), error: vi.fn<() => void>() },
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string, options?: Call): Promise<Answer> => {
      reads.push(path);

      if (path.endsWith('/blast-radius')) {
        previews.push(options?.params);
      }

      if (refused)
        return { error: { message: 'no' }, response: { status: 403, ok: false } };

      if (path.endsWith('/blast-radius'))
        return { data: { status: 'ok', data: blast }, response: { status: 200, ok: true } };

      if (path.endsWith('/overrides'))
        return { data: { status: 'ok', data: overrides }, response: { status: 200, ok: true } };

      if (path.endsWith('/admin/billing/tiers'))
        return { data: { status: 'ok', data: [] }, response: { status: 200, ok: true } };

      if (path.endsWith('/admin/tenants'))
        return { data: { data: [geennoob] }, response: { status: 200, ok: true } };

      return flagsRead;
    },
    PUT: async (path: string, options: Call): Promise<Answer> => {
      puts.push({
        path,
        body: options.body,
        params: options.params,
      });

      return { data: { status: 'ok' }, response: { status: 200, ok: true } };
    },
    DELETE: async (path: string, options: Call): Promise<Answer> => {
      deletes.push({ path, params: options.params });

      return { data: { status: 'ok' }, response: { status: 200, ok: true } };
    },
  },
}));

let mounted: VueWrapper | null = null;
let pinia: Pinia;

beforeEach(() => {
  keys.held = true;
  puts.length = 0;
  deletes.length = 0;
  reads.length = 0;
  previews.length = 0;
  refused = false;
  flagsRead = loadedFlags;
  pinia = createPinia();
  setActivePinia(pinia);
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  queryClient.clear();
});

const settle = async (): Promise<void> => {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
};

async function open(path = '/app/admin/feature-flags'): Promise<void> {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/app/admin/feature-flags', component: { template: '<div />' } }],
  });

  await router.push(path);

  mounted = mount(AdminFeatureFlagsView, {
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

  await settle();
}

const one = <T extends HTMLElement>(selector: string): T =>
  document.body.querySelector<T>(selector)!;

const field = (name: string): HTMLInputElement => one<HTMLInputElement>(`[data-field="${name}"]`);

async function type(selector: string, value: string): Promise<void> {
  const input = one<HTMLInputElement>(selector);

  input.value = value;
  input.dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
}

async function click(selector: string): Promise<void> {
  one(selector).click();
  await settle();
}

describe('AdminFeatureFlagsView', () => {
  it('lists every flag with its state, share and override count, plus the saas restriction', async () => {
    await open();

    const beta = one('[data-flag-name="beta-widgets"]').textContent;

    expect(document.body.querySelectorAll('[data-flag-row]')).toHaveLength(2);
    expect(beta).toContain('25%');
    expect(beta).toContain('1 override');
    expect(beta).toContain('New widget runtime');
    expect(beta).toContain('Off');
    expect(one('[data-flag-name="dark-launch"]').textContent).not.toContain('override');
    expect(one('[data-restricted]').textContent).toContain('earn money with NomNomzBot');
  });

  it('opens the flag named in the address, with only the overrides of that flag', async () => {
    await open('/app/admin/feature-flags?flag=beta-widgets');

    expect(field('key').value).toBe('beta-widgets');
    expect(field('key').disabled).toBe(true);
    expect(document.body.querySelectorAll('[data-override]')).toHaveLength(1);
    expect(one('[data-override]').textContent).toContain('kitte');
    expect(one('[data-override]').textContent).toContain('beta tester');

    await click('[data-flag-name="dark-launch"]');

    expect(field('key').value).toBe('dark-launch');
    expect(document.body.querySelectorAll('[data-override]')).toHaveLength(0);
  });

  it('shows a flag without new, save or override actions when the admin lacks featureflag:write', async () => {
    keys.held = false;
    await open('/app/admin/feature-flags?flag=beta-widgets');

    expect(document.body.querySelectorAll('[data-override]')).toHaveLength(1);
    expect(document.body.querySelector('[data-new]')).toBeNull();
    expect(document.body.querySelector('[data-editor-save]')).toBeNull();
    expect(document.body.querySelector('[data-row-delete]')).toBeNull();
    expect(document.body.querySelector('[data-override-save]')).toBeNull();
  });

  it('shows the counted blast radius before it saves, then sends every field of the definition', async () => {
    await open();
    await click('[data-flag-name="beta-widgets"]');

    expect(field('description').value).toBe('New widget runtime');
    expect(field('rolloutPercentage').value).toBe('25');
    // No tier in the list has this key: the flag keeps it, and the save below sends it back.
    expect(field('minTierKey').textContent).toContain('pro');
    expect(field('deploymentMode').textContent).toContain('Hosted (SaaS)');

    await type('[data-field="rolloutPercentage"]', '50');
    await chooseOption('[data-field="requiresConsent"]', 'age_18_gambling');
    await click('[data-field="isEnabledGlobally"] [role="switch"]');
    await click('[data-editor-save]');

    expect(puts).toHaveLength(0);
    expect(previews).toHaveLength(1);

    expect(previews[0]).toMatchObject({
      path: { flagKey: 'beta-widgets' },
      query: {
        isEnabledGlobally: true,
        rolloutPercentage: 50,
        minTierKey: 'pro',
        requiresConsent: 'age_18_gambling',
        deploymentMode: 'saas',
      },
    });

    expect(one('[role="alertdialog"]').textContent).toContain('12 active channels');
    expect(one('[role="alertdialog"]').textContent).toContain('geennoob');

    await click('[data-confirm-action]');

    expect(puts).toHaveLength(1);

    expect(puts[0]?.body).toEqual({
      key: 'beta-widgets',
      description: 'New widget runtime',
      isEnabledGlobally: true,
      rolloutPercentage: 50,
      minTierKey: 'pro',
      requiresConsent: 'age_18_gambling',
      deploymentMode: 'saas',
    });
  });

  it('never counts or saves a changed flag whose rollout is out of range', async () => {
    await open('/app/admin/feature-flags?flag=beta-widgets');
    await type('[data-field="rolloutPercentage"]', '150');
    await click('[data-editor-save]');

    expect(reads.some((path) => path.endsWith('/blast-radius'))).toBe(false);
    expect(document.body.querySelector('[role="alertdialog"]')).toBeNull();
    expect(puts).toHaveLength(0);
  });

  it('refuses a rollout outside 0 to 100 and a flag with no key', async () => {
    await open();
    await click('[data-new]');

    await click('[data-form-action]');
    expect(fieldErrors(one('[data-dialog="feature-flag"]'))).toEqual(['Fill this in.']);

    await type('[data-field="key"]', 'fresh-flag');
    await type('[data-field="rolloutPercentage"]', '150');
    await click('[data-form-action]');

    expect(one('[data-dialog="feature-flag"]').textContent).toContain('0 to 100');
    expect(puts).toHaveLength(0);
  });

  it('links every label of a new flag to its control and shows a bad rollout in a FieldError', async () => {
    await open();
    await click('[data-new]');

    const editor = one('[data-dialog="feature-flag"]');

    expect(fieldLabels(editor).length).toBeGreaterThanOrEqual(6);
    expect(unlinkedLabels(editor)).toEqual([]);
    expect(fieldErrors(editor)).toEqual([]);

    await type('[data-field="rolloutPercentage"]', '150');
    await click('[data-form-action]');

    expect(fieldErrors(editor)).toContainEqual(expect.stringContaining('0 to 100'));
    expect(field('rolloutPercentage').getAttribute('aria-invalid')).toBe('true');
  });

  it('saves a new flag without a preview because no channel can be reached yet', async () => {
    await open();
    await click('[data-new]');
    await type('[data-field="key"]', 'fresh-flag');
    await click('[data-form-action]');

    expect(puts).toHaveLength(1);

    expect(puts[0]?.body).toMatchObject({
      key: 'fresh-flag',
      isEnabledGlobally: false,
      rolloutPercentage: 100,
    });

    expect(reads.some((path) => path.endsWith('/blast-radius'))).toBe(false);
  });

  it('sets a per-channel override for the chosen flag with its reason and expiry', async () => {
    await open();
    await click('[data-flag-name="dark-launch"]');
    await pickPerson('[data-field="overrideChannel"]', 'geennoob');
    await type('[data-field="overrideReason"]', 'kill switch');
    await click('[data-field="overrideEnabled"] [role="switch"]');
    await click('[data-override-save]');

    expect(one('[role="alertdialog"]').textContent).toContain('Force dark-launch on for');
    expect(puts).toHaveLength(0);

    await click('[data-confirm-action]');

    expect(puts).toHaveLength(1);

    expect(puts[0]?.params).toMatchObject({
      path: { flagKey: 'dark-launch', broadcasterId: '01J0000000000000000000000B' },
    });

    expect(puts[0]?.body).toMatchObject({ isEnabled: true, reason: 'kill switch' });
  });

  it('removes an override and reads the list again', async () => {
    await open('/app/admin/feature-flags?flag=beta-widgets');

    const before = reads.filter((path) => path.endsWith('/overrides')).length;

    await click('[data-override] ~ [data-slot="summary-row-trailing"] [data-row-delete]');

    expect(one('[role="alertdialog"]').textContent).toContain('Remove the beta-widgets override for kitte?');
    expect(deletes).toHaveLength(0);

    await click('[data-confirm-action]');

    expect(deletes).toHaveLength(1);

    expect(deletes[0]?.params).toMatchObject({
      path: { flagKey: 'beta-widgets', broadcasterId: '01J0000000000000000000000A' },
    });

    expect(reads.filter((path) => path.endsWith('/overrides')).length).toBeGreaterThan(before);
  });

  it('tells a list that failed to load apart from a list with no flags', async () => {
    flagsRead = { error: { message: 'down' }, response: { status: 500, ok: false } };
    await open();

    expect(document.body.textContent).toContain('The feature flags could not load.');
    expect(document.body.textContent).not.toContain('No flag exists yet.');

    mounted?.unmount();
    flagsRead = { data: { status: 'ok', data: [] }, response: { status: 200, ok: true } };
    await open();

    expect(document.body.textContent).toContain('No flag exists yet.');
    expect(document.body.textContent).not.toContain('The feature flags could not load.');
  });

  it('says so when the platform admin may not read the flags', async () => {
    refused = true;
    await open();

    expect(document.body.textContent).toContain('You may not see the feature flags.');
    expect(document.body.querySelectorAll('[data-flag-row]')).toHaveLength(0);
  });

  it('is a registered admin route with copy in both locales', () => {
    expect(dashboardAdminFeatureFlagsRoute.name).toBe('dashboard-admin-feature-flags');
    expect(dashboardAdminFeatureFlagsRoute.path).toBe('admin/feature-flags');

    expect(Object.keys(nl.dashboard.admin.featureFlags).sort()).toEqual(
      Object.keys(en.dashboard.admin.featureFlags).sort(),
    );
  });
});
