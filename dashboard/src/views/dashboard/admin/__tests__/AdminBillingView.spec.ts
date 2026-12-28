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

import { chooseOption } from '@/__tests__/chooseOption';
import { pickPerson } from '@/__tests__/choosePerson';
import { queryClient } from '@/api/queryClient';
import { i18n } from '@/i18n';
import { keysOf } from '@/lib/array';

import AdminBillingView from '../AdminBillingView.vue';
import en from '../i18n/en.json';

type Call = {
  method: string;
  path: string;
  body?: unknown;
};

const calls: Call[] = [];

const tier = {
  id: 't1',
  key: 'pro',
  displayName: 'Pro',
  priceCents: 900,
  currency: 'USD',
  allowsCustomBotName: true,
  prioritySupport: false,
  sortOrder: 2,
  limits: [{ limitKey: 'commands', limitValue: 50 }],
  isPublic: true,
};

const invoice = {
  id: 'i1',
  number: 'INV-1',
  status: 'paid',
  amountDueCents: 900,
  amountPaidCents: 900,
  currency: 'USD',
  issuedAt: '2026-10-01T10:00:00Z',
  dunningStatus: 'none',
  amountRefundedCents: 0,
};

const reads = {
  '/tiers': [tier],
  '/invites': [{
    id: 'v1',
    code: 'WELCOME',
    maxRedemptions: 5,
    redemptionCount: 2,
    grantsTierKey: 'pro',
    grantsFoundersBadge: false,
  }, {
    id: 'v2',
    code: 'OLDCODE',
    maxRedemptions: 3,
    redemptionCount: 1,
    grantsFoundersBadge: false,
    expiresAt: '2020-01-01T00:00:00Z',
  }],
  '/priced-units': [{
    id: 'u1',
    unitKey: 'tts',
    currency: 'EUR',
    priceMinorUnitsPerBatch: 40,
    batchSize: 1000,
  }],
  '/channel-choices/billing': [{
    id: 'c1',
    login: 'quiet_one',
    displayName: 'Quiet One',
    provider: 'twitch',
  }],
  '/invoices': [invoice],
  '/grants': [],
  '/preview': { affectedTenantCount: 7, sampleChannelNames: ['Quiet_One'] },
} as const satisfies Record<string, unknown>;

let listing: 'loaded' | 'empty' | 'broken' = 'loaded';

const answer = (path: string): unknown => {
  if (listing === 'broken')
    return { error: { message: 'down' }, response: { status: 500, ok: false } };

  if (listing === 'empty')
    return { data: { data: [] }, response: { status: 200, ok: true } };

  const suffix = keysOf(reads).find((key) => path.endsWith(key))!;

  return { data: { data: reads[suffix] }, response: { status: 200, ok: true } };
};

const write = async (method: string, path: string, options?: { body?: unknown }) => {
  calls.push({
    method,
    path,
    body: options?.body,
  });

  return { data: { data: {} }, response: { status: 200, ok: true } };
};

// The signed-in admin holds the billing role: every billing key, and not the key of the tenants list.
vi.mock('@/composables/usePlatformCan', () => ({
  usePlatformCan: () => ({
    known: { value: true },
    can: (key: string) => key.startsWith('billing:'),
  }),
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string) => answer(path),
    PUT: (path: string, options?: { body?: unknown }) => write('PUT', path, options),
    POST: (path: string, options?: { body?: unknown }) => write('POST', path, options),
  },
}));

let mounted: VueWrapper | null = null;
let pinia: Pinia;

beforeEach(() => {
  calls.length = 0;
  listing = 'loaded';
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
  await new Promise((done) => setTimeout(done, 350));
  await flushPromises();
};

async function open(): Promise<void> {
  mounted = mount(AdminBillingView, {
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

const hook = (selector: string): HTMLElement => document.body.querySelector<HTMLElement>(selector)!;
const text = (): string => document.body.textContent ?? '';

async function press(selector: string): Promise<void> {
  hook(selector).click();
  await settle();
}

async function type(selector: string, value: string): Promise<void> {
  const input = document.body.querySelector<HTMLInputElement>(selector)!;

  input.value = value;
  input.dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
}

describe('AdminBillingView', () => {
  it('lists tiers, invites and priced units from the server', async () => {
    await open();

    expect(text()).toContain('Pro');
    expect(text()).toContain('WELCOME');
    expect(text()).toContain('2 of 5 used');
    expect(text()).toContain('tts');
    expect(text()).toContain('earn money with NomNomzBot');
  });

  it('revokes one invite code by its id, and only after the confirm', async () => {
    await open();

    hook('[data-invite-row="v1"] [data-invite-revoke]').click();
    await settle();

    expect(text()).toContain('Revoke WELCOME?');
    expect(calls.filter((call) => call.path.includes('/revoke'))).toHaveLength(0);

    hook('[data-confirm-action]').click();
    await settle();

    const posts = calls.filter((call) => call.path.includes('/revoke'));

    expect(posts).toHaveLength(1);
    expect(posts.map((post) => post.method)).toStrictEqual(['POST']);
  });

  it('marks a revoked or expired code and offers no second revoke on it', async () => {
    await open();

    const row = hook('[data-invite-row="v2"]');

    expect(row.textContent).toContain('Revoked or expired');
    expect(row.querySelector('[data-invite-revoke]')).toBeNull();
    expect(hook('[data-invite-row="v1"]').textContent).not.toContain('Revoked or expired');
  });

  it('names the tier an invite code grants by its display name, never its internal key', async () => {
    await open();

    expect(hook('[data-invite-row="v1"] [data-invite-tier]').textContent?.trim()).toBe('Pro');
  });

  it('counts the affected channels before it saves a tier, and sends that count back', async () => {
    await open();

    hook('[data-tier-edit]').click();
    await settle();
    hook('[data-tier-form] [data-form-action]').click();
    await settle();

    expect(text()).toContain('7 channels are on this tier');
    expect(calls.filter((call) => call.method === 'PUT')).toHaveLength(0);

    hook('[data-confirm-action]').click();
    await settle();

    const put = calls.find((call) => call.method === 'PUT')!;

    expect(put.path).toContain('/tiers/{tierId}');
    const sent = put.body as { confirmedAffectedTenantCount: number };

    expect(sent.confirmedAffectedTenantCount).toBe(7);
  });

  it('names the old and new price and the removed limit, then saves the tier without that limit', async () => {
    await open();
    await press('[data-tier-edit]');
    await type('[data-tier-price]', '1200');
    await press('[data-tier-limit="commands"] [data-tier-limit-remove]');
    await press('[data-tier-form] [data-form-action]');

    expect(text()).toContain('The price changes from $9.00 to $12.00.');
    expect(text()).toContain('The limit for commands is removed (it was: 50).');
    expect(calls).toHaveLength(0);

    await press('[data-confirm-action]');

    expect(calls).toHaveLength(1);
    expect(calls[0]?.body).toMatchObject({ priceCents: 1200, limits: [] });
  });

  it('never sends an emptied tier price as zero', async () => {
    await open();
    await press('[data-tier-edit]');
    await type('[data-tier-price]', '');

    expect(document.body.querySelector<HTMLButtonElement>('[data-tier-form] [data-form-action]')!.disabled).toBe(true);

    await press('[data-tier-form] [data-form-action]');

    expect(document.body.querySelector('[data-confirm-action]')).toBeNull();
    expect(calls).toHaveLength(0);
  });

  it('names the old and new price of a unit that is priced already, and saves only after the confirm', async () => {
    await open();
    await press('[data-unit-new]');
    await chooseOption('[data-unit-key]', 'tts');
    await type('[data-unit-price]', '55');
    await press('[data-unit-form] [data-form-action]');

    expect(text()).toContain('The price changes from €0.40 per 1,000 to €0.55 per 1,000.');
    expect(calls).toHaveLength(0);

    await press('[data-confirm-action]');

    expect(calls.map((call) => call.body)).toEqual([{
      unitKey: 'tts',
      currency: 'EUR',
      priceMinorUnitsPerBatch: 55,
      batchSize: 1000,
    }]);
  });

  it('tells lists that failed to load apart from empty ones', async () => {
    listing = 'broken';
    await open();

    expect(text()).toContain('The tiers could not load.');
    expect(text()).toContain('The priced units could not load.');
    expect(document.body.querySelector('[data-unit-new]')).toBeNull();

    mounted?.unmount();
    listing = 'empty';
    await open();

    expect(text()).toContain('No tiers exist yet.');
    expect(text()).toContain('No units are priced yet.');
  });

  it('shows the amount before it refunds an invoice', async () => {
    await open();

    await pickPerson('[data-billing-channel]', 'quiet');
    await settle();
    hook('[data-invoice-refund]').click();
    await settle();

    expect(text()).toContain('Refund $9.00?');
    expect(calls.filter((call) => call.path.includes('/refund'))).toHaveLength(0);

    hook('[data-confirm-action]').click();
    await settle();

    expect(calls.some((call) => call.path.includes('/invoices/{invoiceId}/refund'))).toBe(true);
  });
});
