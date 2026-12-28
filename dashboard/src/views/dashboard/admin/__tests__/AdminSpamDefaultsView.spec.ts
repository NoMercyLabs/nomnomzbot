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
import { toast } from 'vue-sonner';

import { queryClient } from '@/api/queryClient';
import { i18n } from '@/i18n';

import AdminSpamDefaultsView from '../AdminSpamDefaultsView.vue';
import en from '../i18n/en.json';
import nl from '../i18n/nl.json';
import { dashboardAdminSpamDefaultsRoute } from '../route';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};

const puts: Record<string, unknown>[] = [];
let refused: boolean = false;
let failSave: boolean = false;

const descriptor = (key: string, group: string, over: Record<string, unknown> = {}) =>
  ({
    key,
    group,
    labelKey: `spam_setting_${key}_label`,
    explanationKey: `spam_setting_${key}_explanation`,
    costKey: `spam_setting_${key}_cost`,
    isToggle: false,
    ...over,
  }) as const satisfies Record<string, unknown>;

const policy = {
  settings: {
    isEnabled: true,
    dryRun: false,
    accountAgeGateDays: 7,
    qualifyNoStandingShare: 0.8,
    dequalifyNoStandingShare: 0.5,
    lockdownMinutes: 30,
    windowSeconds: 300,
    maxWindowSeconds: 900,
    lockdownMaxMinutes: 120,
    networkSubscribe: true,
    trustThresholds: {
      establishedDays: 30,
      establishedMessages: 100,
      establishedDistinctActiveDays: 10,
      establishedStrikeFreeDays: 14,
    },
  },
  // cspell:ignore catalogue (the bot's wire name for the list)
  catalogue: [
    descriptor('IsEnabled', 'master', { isToggle: true }),
    descriptor('DryRun', 'master', { isToggle: true }),
    descriptor('TrustThresholds', 'trust', { isToggle: true }),
    descriptor('AccountAgeGateDays', 'newcomers', { minimum: 0, maximum: 365 }),
    descriptor('QualifyNoStandingShare', 'campaign', { minimum: 0.5, maximum: 1 }),
    descriptor('DequalifyNoStandingShare', 'campaign', { minimum: 0.3, maximum: 0.95 }),
    descriptor('WindowSeconds', 'campaign', { minimum: 30, maximum: 3600 }),
    descriptor('MaxWindowSeconds', 'campaign', { minimum: 60, maximum: 7200 }),
    descriptor('LockdownMaxMinutes', 'lockdown', { minimum: 1, maximum: 1440 }),
    descriptor('LockdownMinutes', 'lockdown', { minimum: 1, maximum: 240 }),
    descriptor('NetworkSubscribe', 'network', {
      isToggle: true,
      pendingSlice: 'S-SPAM-NETWORK',
      inactiveReasonKey: 'spam_setting_network_subscribe_inactive',
    }),
  ],
  invariants: [{ decision: 'SD8', guaranteeKey: 'spam_invariant_sd8_guarantee' }],
  isPinned: false,
};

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
    GET: async (): Promise<Answer> => {
      if (refused)
        return { error: { message: 'no' }, response: { status: 403, ok: false } };

      return { data: { status: 'ok', data: policy }, response: { status: 200, ok: true } };
    },
    PUT: async (_path: string, options: { body: Record<string, unknown> }): Promise<Answer> => {
      puts.push(options.body);

      if (failSave) {
        failSave = false;

        return { error: { message: 'boom' }, response: { status: 500, ok: false } };
      }

      return { data: { status: 'ok' }, response: { status: 200, ok: true } };
    },
  },
}));

let mounted: VueWrapper | null = null;
let pinia: Pinia;

beforeEach(() => {
  keys.held = true;
  puts.length = 0;
  refused = false;
  failSave = false;
  vi.mocked(toast.error).mockClear();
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

async function open(): Promise<void> {
  mounted = mount(AdminSpamDefaultsView, {
    attachTo: document.body,
    global: {
      plugins: [
        i18n,
        pinia,
        [
          VueQueryPlugin,
          { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) },
        ],
      ],
    },
  });

  await settle();
}

const row = (key: string): HTMLElement =>
  document.body.querySelector<HTMLElement>(`[data-setting="${key}"]`)!;
const field = (key: string): HTMLInputElement => row(key).querySelector('input')!;
const saveButton = (): HTMLButtonElement =>
  document.body.querySelector<HTMLButtonElement>('[data-editor-save]')!;

async function type(key: string, value: string): Promise<void> {
  const input = field(key);

  input.value = value;
  input.dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
}

describe('AdminSpamDefaultsView', () => {
  it('renders one control per catalog entry, grouped, with the saas restriction and the guarantees', async () => {
    await open();

    expect(document.body.querySelectorAll('[data-group]')).toHaveLength(6);
    expect(field('accountAgeGateDays').value).toBe('7');
    expect(field('establishedDays').value).toBe('30');

    expect(row('isEnabled').querySelector('[role="checkbox"]')?.getAttribute('aria-checked')).toBe(
      'true',
    );

    expect(row('networkSubscribe').querySelector('[data-inactive]')).not.toBeNull();
    expect(row('networkSubscribe').textContent).toContain('does not exist yet');
    expect(row('networkSubscribe').textContent).not.toContain('S-SPAM');
    expect(row('accountAgeGateDays').querySelector('[data-inactive]')).toBeNull();

    expect(document.body.querySelector('[data-restricted]')?.textContent).toContain(
      'earn money with NomNomzBot',
    );

    expect(document.body.querySelector('[data-invariants]')?.textContent).toContain(
      'never actioned automatically',
    );
  });

  it('shows each switch as its on or off state and no Save when the admin lacks featureflag:write', async () => {
    keys.held = false;
    await open();

    expect(row('isEnabled').querySelector('[role="checkbox"]')).toBeNull();

    expect(
      row('isEnabled').querySelector('[data-slot="enabled-state"]')?.getAttribute('data-state'),
    ).toBe('on');

    expect(document.body.querySelector('[data-editor-save]')).toBeNull();
  });

  it('keeps Save off until something changed, then sends the whole record with the change', async () => {
    await open();
    expect(saveButton().disabled).toBe(true);

    await type('accountAgeGateDays', '14');
    await type('establishedDays', '45');
    row('dryRun').querySelector<HTMLElement>('[role="checkbox"]')!.click();
    await settle();
    expect(saveButton().disabled).toBe(false);

    saveButton().click();
    await settle();

    expect(puts).toHaveLength(1);

    expect(puts[0]).toMatchObject({
      isEnabled: true,
      dryRun: true,
      accountAgeGateDays: 14,
      qualifyNoStandingShare: 0.8,
      trustThresholds: { establishedDays: 45, establishedMessages: 100 },
    });
  });

  it('offers Try again on a failed save, and the button sends the same record again', async () => {
    await open();
    await type('accountAgeGateDays', '14');
    failSave = true;
    saveButton().click();
    await settle();

    expect(puts).toHaveLength(1);
    expect(toast.error).toHaveBeenCalledTimes(1);

    const options = vi.mocked(toast.error).mock.lastCall?.[1] as {
      action: { label: string; onClick: () => void };
    };

    expect(options.action.label).toBe(i18n.global.t('common.flow.retry'));

    options.action.onClick();
    await settle();

    expect(puts).toHaveLength(2);
    expect(puts[1]).toEqual(puts[0]);
  });

  // Owner 2026-11-19: Save stays in view (it sits in the fixed page header, outside the scrolling body) and is the
  // primary button only while a change waits.
  it('keeps Save in view and turns it primary only while a change waits', async () => {
    await open();
    expect(saveButton().dataset.variant).toBe('outline');
    expect(saveButton().closest('[data-slot="page-body"]')).toBeNull();

    await type('accountAgeGateDays', '14');

    expect(saveButton().dataset.variant).toBe('default');
  });

  it('refuses a value outside the range the bot reported and names the range', async () => {
    await open();
    await type('accountAgeGateDays', '999');

    expect(saveButton().disabled).toBe(true);
    expect(row('accountAgeGateDays').textContent).toContain('0 to 365');
    expect(puts).toHaveLength(0);
  });

  it.each(['', '-1'])('names the trust field that keeps Save off when it holds "%s"', async (value) => {
    await open();
    await type('establishedDays', value);

    expect(saveButton().disabled).toBe(true);
    expect(row('establishedDays').textContent).toContain('Enter 0 or a higher number.');
    expect(field('establishedDays').getAttribute('aria-invalid')).toBe('true');
    expect(row('establishedMessages').querySelector('[data-invalid]')).toBeNull();

    await type('establishedDays', '45');

    expect(saveButton().disabled).toBe(false);
    expect(row('establishedDays').querySelector('[data-invalid]')).toBeNull();
  });

  it('refuses an exoneration share that is not below the campaign share', async () => {
    await open();
    await type('dequalifyNoStandingShare', '0.9');

    expect(saveButton().disabled).toBe(true);
    expect(row('dequalifyNoStandingShare').textContent).toContain('must stay below');
  });

  it('refuses a group hard cap shorter than the group window, with the bot copy', async () => {
    await open();
    await type('maxWindowSeconds', '200');

    expect(saveButton().disabled).toBe(true);

    expect(row('maxWindowSeconds').textContent).toContain(
      'at least as long as how long a group is watched',
    );

    expect(puts).toHaveLength(0);

    await type('maxWindowSeconds', '300');
    expect(saveButton().disabled).toBe(false);
  });

  it('refuses a lockdown ceiling shorter than the lockdown, with the bot copy', async () => {
    await open();
    await type('lockdownMaxMinutes', '10');

    expect(saveButton().disabled).toBe(true);

    expect(row('lockdownMaxMinutes').textContent).toContain(
      'at least as long as how long it stays tightened',
    );
  });

  it('says so when the platform admin may not read the defaults', async () => {
    refused = true;
    await open();

    expect(document.body.textContent).toContain('You may not see the spam defaults.');
    expect(document.body.querySelectorAll('[data-group]')).toHaveLength(0);
  });

  it('is a registered admin route with copy in both locales', () => {
    expect(dashboardAdminSpamDefaultsRoute.name).toBe('dashboard-admin-spam-defaults');
    expect(dashboardAdminSpamDefaultsRoute.path).toBe('admin/spam-defaults');

    expect(Object.keys(nl.dashboard.admin.spamDefaults.settings).sort()).toEqual(
      Object.keys(en.dashboard.admin.spamDefaults.settings).sort(),
    );

    expect(Object.keys(nl.dashboard.admin.spamDefaults.groups).sort()).toEqual(
      Object.keys(en.dashboard.admin.spamDefaults.groups).sort(),
    );
  });
});
