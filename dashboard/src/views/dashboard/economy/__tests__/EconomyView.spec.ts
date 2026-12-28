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

import { chooseOption } from '@/__tests__/chooseOption';
import { pickPerson } from '@/__tests__/choosePerson';
import { currencyConfigKey, earningRulesKey } from '@/api/economy';
import { i18n } from '@/i18n';

import { chooseTarget, openTargetPicker } from '@/components/layout/__tests__/targetPickerDom';

import EconomyView from '../EconomyView.vue';
import en from '../i18n/en.json';
import nl from '../i18n/nl.json';

type Options = {
  params?: { path?: Record<string, unknown> };
  body?: Record<string, unknown>;
};
type Call = {
  method: string;
  path: string;
  path_: Record<string, unknown> | undefined;
  body: Record<string, unknown> | undefined;
};
type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};
type Row = Record<string, unknown>;

const calls: Call[] = [];
// What the server answers for a channel with no saved currency row: the one set of defaults.
const defaultCurrency = {
  id: '00000000000000000000000000',
  currencyName: 'points',
  currencyNamePlural: 'points',
  iconUrl: null,
  isEnabled: false,
  startingBalance: 0,
  maxBalance: null,
  decimalPlaces: 0,
} as const satisfies Row;
let config: Row | null = null;
let refusal: Row | null = null;
let rules: Row[] = [];
let jars: Row[] = [];
let invites: Row[] = [];
let catalog: Row[] = [];
let boards: Row[] = [];
let accounts: Row[] = [];
let searches: (string | undefined)[] = [];

const ok = (data: unknown): Answer => ({ data: { data }, response: { status: 200, ok: true } });

const rule = (id: string, source: string, overrides: Row = {}) =>
  ({
    id,
    source,
    isEnabled: true,
    rate: 5,
    unitWindowSeconds: null,
    perWindowCap: null,
    perStreamCap: null,
    minRoleLevel: null,
    configSchemaVersion: 1,
    bonusConfig: null,
    ...overrides,
  }) as const satisfies Row;

const imageLink = (name: string): string => `/api/v1/assets/file/c1/${name}`;

const image = (name: string) =>
  ({
    id: name,
    name,
    displayName: name,
    kind: 'image',
    url: `${imageLink(name)}?v=1`,
  }) as const satisfies Row;

const jar = (id: string, name: string, overrides: Row = {}) =>
  ({
    id,
    ownerBroadcasterId: 'c1',
    name,
    description: null,
    goalAmount: 1000,
    balance: 250,
    iconUrl: null,
    isOpen: true,
    maxWithdrawalPerChannel: null,
    createdAt: '2026-10-01T10:00:00Z',
    ...overrides,
  }) as const satisfies Row;

const account = (id: string, name: string, overrides: Row = {}) =>
  ({
    id: `a-${id}`,
    viewerUserId: id,
    viewerTwitchUserId: `t-${id}`,
    viewerDisplayName: name,
    viewerAvatarUrl: null,
    balance: 120,
    lifetimeEarned: 300,
    lifetimeSpent: 180,
    isFrozen: false,
    lastActivityAt: '2026-10-01T10:00:00Z',
    ...overrides,
  }) as const satisfies Row;

const directoryRow = (id: string, overrides: Row = {}) =>
  ({
    id,
    login: `drift_${id}`,
    displayName: `Drift ${id}`,
    isLive: false,
    provider: 'twitch',
    onBot: true,
    ...overrides,
  }) as const satisfies Row;

function read(path: string, options?: { params?: { query?: { Search?: string } } }): Answer {
  if (path.endsWith('/economy/accounts')) {
    const search = options?.params?.query?.Search;

    searches.push(search);

    return {
      data: {
        data: accounts.filter((row) =>
          search === undefined || String(row.viewerDisplayName).includes(search)),
        hasMore: false,
      },
      response: { status: 200, ok: true },
    };
  }

  // The first row is not on this bot and the second is the inviting channel: neither can be invited.
  if (path.endsWith('/channels/directory'))
    return ok([
      directoryRow('77', { onBot: false }),
      directoryRow('c1'),
      directoryRow('chan-2'),
    ]);

  if (path.endsWith('/economy/config'))
    return ok(config);

  if (path.endsWith('/earning-rules'))
    return ok(rules);

  if (path.endsWith('/jars/invites'))
    return ok(invites);

  if (path.endsWith('/jars'))
    return ok(jars);

  if (path.endsWith('/economy/catalog'))
    return ok(catalog);

  if (path.endsWith('/commands'))
    return ok([{ id: 'c1', name: 'hello' }]);

  if (path.endsWith('/leaderboards/configs'))
    return ok(boards);

  if (path.endsWith('/assets'))
    return ok([image('nomz'), image('jar'), image('hat')]);

  return ok(null);
}

function write(method: string, path: string, options?: Options): Answer {
  const params = options?.params?.path;
  const body = options?.body ?? {};

  calls.push({
    method,
    path,
    path_: params,
    body: options?.body,
  });

  if (method === 'PUT' && path.endsWith('/economy/config') && refusal !== null) {
    return { error: refusal, response: { status: 400, ok: false } };
  }

  if (method === 'PUT' && path.endsWith('/economy/config')) {
    config = { id: 'cfg', ...body };
  }

  if (method === 'PUT' && path.endsWith('/earning-rules')) {
    const known = rules.some((row) => row.source === body.source);

    rules = known
      ? rules.map((row) =>
          row.source === body.source
            ? { ...row, ...body }
            : row)
      : [...rules, rule('new', String(body.source), body)];
  }

  if (method === 'DELETE' && path.endsWith('{ruleId}')) {
    rules = rules.filter((row) => row.id !== params?.ruleId);
  }

  if (method === 'POST' && path.endsWith('/economy/catalog')) {
    catalog = [
      ...catalog,
      {
        id: 'i-new',
        cost: 0,
        isEnabled: true,
        ...body,
      },
    ];
  }

  if (method === 'PUT' && path.endsWith('/leaderboards/configs')) {
    boards = [...boards, { id: 'b-new', ...body }];
  }

  if (method === 'POST' && path.endsWith('/jars')) {
    const created = jar('j-new', String(body.name), body);

    jars = [...jars, created];
  }

  if (method === 'POST' && path.endsWith('/freeze')) {
    accounts = accounts.map((row) =>
      row.viewerUserId === params?.viewerUserId
        ? { ...row, isFrozen: body.frozen }
        : row);
  }

  if (method === 'POST' && path.endsWith('/adjust')) {
    accounts = accounts.map((row) =>
      row.viewerUserId === params?.viewerUserId
        ? { ...row, balance: Number(row.balance) + Number(body.amount) }
        : row);
  }

  if (method === 'PATCH') {
    jars = jars.map((row) =>
      row.id === params?.jarId
        ? { ...row, ...body }
        : row);
  }

  if (method === 'DELETE' && path.endsWith('{jarId}')) {
    jars = jars.filter((row) => row.id !== params?.jarId);
  }

  return { response: { status: 200, ok: true } };
}

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string, options?: { params?: { query?: { Search?: string } } }) =>
      read(path, options),
    POST: async (path: string, options?: Options) => write('POST', path, options),
    PUT: async (path: string, options?: Options) => write('PUT', path, options),
    PATCH: async (path: string, options?: Options) => write('PATCH', path, options),
    DELETE: async (path: string, options?: Options) => write('DELETE', path, options),
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

const allKeys = [
  'economy:config:read',
  'economy:config:write',
  'economy:earning-rules:read',
  'economy:earning-rules:write',
  'economy:earning-rules:delete',
  'economy:jars:read',
  'economy:jars:create',
  'economy:jars:update',
  'economy:jars:invite',
  'economy:jars:membership:accept',
  'economy:jars:delete',
  'economy:catalog:read',
  'economy:catalog:create',
  'economy:catalog:update',
  'economy:catalog:delete',
  'economy:leaderboards:config:read',
  'economy:leaderboards:config:write',
  'economy:leaderboards:config:delete',
  'economy:accounts:read',
  'economy:account:adjust',
  'economy:account:freeze',
];
const access = vi.hoisted(() => ({ held: [] as string[] }));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => access.held.includes(key),
  }),
}));

let mounted: VueWrapper | null = null;
let pinia: Pinia;
let queries: QueryClient;

beforeEach(() => {
  access.held = allKeys;
  localStorage.clear();
  calls.length = 0;
  config = { ...defaultCurrency };
  refusal = null;
  rules = [rule('r1', 'ChatMessage'), rule('r2', 'Follow', { isEnabled: false, rate: 50 })];
  jars = [jar('j1', 'New camera')];
  invites = [];
  catalog = [];
  boards = [];
  accounts = [account('u1', 'Alice'), account('u2', 'Bob', { isFrozen: true })];
  searches = [];
  pinia = createPinia();
  setActivePinia(pinia);
  queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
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

async function open(view: string): Promise<void> {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/app/economy',
        name: 'dashboard-economy',
        component: { template: '<div />' },
      },
    ],
  });

  await router.push(`/app/economy?view=${view}`);

  mounted?.unmount();

  mounted = mount(EconomyView, {
    attachTo: document.body,
    global: { plugins: [i18n, pinia, router, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await settle();
}

const buttonByText = (label: string): HTMLButtonElement =>
  [...document.body.querySelectorAll<HTMLButtonElement>('button')].find(
    (b) => b.textContent?.trim() === label,
  ) as HTMLButtonElement;
const field = (label: string): HTMLInputElement =>
  document.body.querySelector(`[aria-label="${label}"]`) as HTMLInputElement;
const rowOf = (kind: string, name: string): HTMLElement =>
  document.body.querySelector(`[data-${kind}-name="${name}"]`) as HTMLElement;
const names = (kind: string): (string | undefined)[] =>
  [...document.body.querySelectorAll<HTMLElement>(`[data-${kind}-row]`)].map(
    (row) => row.getAttribute(`data-${kind}-name`) ?? undefined,
  );
const writes = (method: string): Call[] => calls.filter((call) => call.method === method);

async function type(el: HTMLInputElement, value: string): Promise<void> {
  el.value = value;
  el.dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
}

async function click(el: HTMLElement): Promise<void> {
  el.click();
  await settle();
}

const imagePicker = (label: string): HTMLElement =>
  document.body.querySelector(`[role="combobox"][aria-label^="${label}:"]`) as HTMLElement;

async function pickImage(label: string, name: string): Promise<void> {
  await click(imagePicker(label));
  await click(document.body.querySelector(`[data-asset-option="${name}"]`) as HTMLElement);
}

const tabLabels = (): string[] =>
  [...document.body.querySelectorAll<HTMLElement>('[role="tab"]')].map(
    (tab) => tab.textContent?.trim() ?? '',
  );
const present = (selector: string): boolean => document.body.querySelector(selector) !== null;

describe('Economy page gating', () => {
  it('lists only the tabs whose read key is held', async () => {
    access.held = ['economy:jars:read', 'economy:catalog:read'];

    await open('jars');

    const { jars: jarsTab, catalog: catalogTab } = en.dashboard.economy.tabs;

    expect(tabLabels()).toEqual([jarsTab, catalogTab]);
  });

  it('shows no create button and no row actions for read-only keys', async () => {
    access.held = ['economy:earning-rules:read', 'economy:jars:read'];

    await open('rules');

    expect(buttonByText(en.dashboard.economy.rules.new)).toBeUndefined();
    expect(present('[role="switch"]')).toBe(false);
    expect(present('[data-slot="enabled-state"]')).toBe(true);

    await click(rowOf('rule', 'ChatMessage'));

    expect(document.body.querySelector('[data-rule-rate]')!.matches(':disabled')).toBe(true);
    expect(present('[data-editor-save], [data-editor-delete]')).toBe(false);
  });

  it('shows the jar, catalog and currency state as a badge instead of a switch without write', async () => {
    access.held = ['economy:jars:read', 'economy:catalog:read', 'economy:config:read'];

    catalog = [
      {
        id: 'i1',
        name: 'Hat',
        cost: 5,
        isEnabled: true,
      },
    ];

    await open('jars');

    expect(present('[role="switch"]')).toBe(false);
    expect(present('[data-jar-row] + * [data-slot="enabled-state"]')).toBe(true);

    await open('catalog');

    const itemState = document.body.querySelector('[data-catalog-row] + * [data-slot="enabled-state"]');

    expect(present('[data-catalog-row] + * [role="switch"]')).toBe(false);
    expect(itemState?.getAttribute('data-state')).toBe('on');

    await open('currency');

    expect(present('[data-currency-form] [role="checkbox"]')).toBe(false);
    expect(present('[data-currency-form] [data-slot="enabled-state"]')).toBe(true);
  });

  // Stoney 2026-10-21: "some content is cut off or super small". The 36 px info button left the "Highest balance"
  // label about 14 px away and made its row taller than the others; the row pulls the button in beside the label.
  it('keeps the info button of the Highest balance label beside it without a taller row', async () => {
    await open('currency');

    const row = document.body.querySelector<HTMLElement>('[data-field-hint-row]');

    expect(row?.querySelector('[data-slot="field-label"]')?.textContent).toContain('Highest balance');
    expect(row?.querySelector('[data-slot="field-info"]')).not.toBeNull();
    expect(row?.classList.contains('gap-0')).toBe(true);
    expect(row?.classList.contains('-my-2')).toBe(true);
  });

  it('shows the switches when the write keys are held', async () => {
    catalog = [
      {
        id: 'i1',
        name: 'Hat',
        cost: 5,
        isEnabled: true,
      },
    ];

    await open('catalog');

    expect(present('[data-catalog-row] + * [role="switch"]')).toBe(true);
    expect(present('[data-slot="enabled-state"]')).toBe(false);

    await open('currency');

    expect(present('[data-currency-form] [role="checkbox"]')).toBe(true);
  });

  it('hides the jar invite and delete actions without their keys', async () => {
    access.held = ['economy:jars:read'];

    await open('jars');

    expect(buttonByText(en.dashboard.economy.jars.new)).toBeUndefined();

    await click(rowOf('jar', 'New camera'));

    expect(present('[data-jar-editor]')).toBe(true);
    expect(present('[data-jar-invite], [data-editor-delete], [data-editor-save]')).toBe(false);
  });

  it('hides catalog and leaderboard edit and delete without their keys', async () => {
    access.held = ['economy:catalog:read', 'economy:leaderboards:config:read'];

    catalog = [
      {
        id: 'i1',
        name: 'Hat',
        cost: 5,
        isEnabled: true,
      },
    ];

    await open('catalog');

    await click(rowOf('catalog', 'Hat'));

    expect(present('[data-catalog-editor]')).toBe(true);
    expect(present('[data-editor-delete], [data-editor-save]')).toBe(false);
    expect(buttonByText(en.dashboard.economy.catalog.new)).toBeUndefined();
  });

  it('hides the currency save button without the write key', async () => {
    access.held = ['economy:config:read'];

    await open('currency');

    expect(present('[data-currency-form]')).toBe(true);
    expect(present('[form="currency-form"]')).toBe(false);
  });

  it('shows the create button, and no edit or delete on the rule rows, like Commands', async () => {
    await open('rules');

    expect(buttonByText(en.dashboard.economy.rules.new)).toBeDefined();
    expect(present('[data-list-sort]')).toBe(true);
    expect(present('[data-row-edit], [data-row-delete]')).toBe(false);
  });
});

describe('Economy page', () => {
  it('sets up the currency the channel has none of, and saves the typed values', async () => {
    await open('currency');
    await type(field('Currency name'), 'Nomz');
    await type(field('Starting balance'), '100');
    await click(document.body.querySelector<HTMLElement>('[form="currency-form"]')!);

    expect(writes('PUT')).toHaveLength(1);

    expect(writes('PUT')[0]!.body).toMatchObject({
      currencyName: 'Nomz',
      startingBalance: 100,
      isEnabled: false,
    });

    expect(config?.currencyName).toBe('Nomz');
  });

  it('shows the defaults the server sends for a channel with no currency row', async () => {
    config = {
      ...defaultCurrency,
      currencyName: 'server-default',
      startingBalance: 7,
    };

    await open('currency');

    expect(field('Currency name').value).toBe('server-default');
    expect(field('Starting balance').value).toBe('7');
    expect(field('Highest balance').value).toBe('');
  });

  it('shows the reason the server gives when it refuses the currency', async () => {
    refusal = { status: 'error', message: 'Decimal places must be between 0 and 8.' };

    await open('currency');
    await type(field('Decimal places'), '9');
    await click(document.body.querySelector<HTMLElement>('[form="currency-form"]')!);

    expect(writes('PUT')[0]!.body).toMatchObject({ decimalPlaces: 9 });

    const alert = document.body.querySelector('[data-currency-form] [role="alert"]');

    expect(alert?.textContent).toContain('Decimal places must be between 0 and 8.');
  });

  it('leaves the limits to the server instead of a second copy in the form', async () => {
    await open('currency');

    expect(field('Decimal places').getAttribute('max')).toBeNull();
  });

  it('lists each earning rule by its source', async () => {
    await open('rules');

    expect(names('rule')).toEqual(['ChatMessage', 'Follow']);
    expect(rowOf('rule', 'Follow').textContent).toContain('Off');
  });

  it('turns a rule on by sending the whole rule with the flag flipped', async () => {
    await open('rules');
    await click(rowOf('rule', 'Follow').parentElement!.querySelector('button[role="switch"]') as HTMLElement);

    expect(writes('PUT')[0]!.body).toMatchObject({
      source: 'Follow',
      isEnabled: true,
      rate: 50,
    });

    expect(rowOf('rule', 'Follow').textContent).not.toContain('Off');
  });

  it('changes the rate of a rule in the editor beside the list', async () => {
    await open('rules');
    await click(rowOf('rule', 'ChatMessage'));
    await type(document.body.querySelector('[data-rule-rate]') as HTMLInputElement, '8');
    await click(document.body.querySelector('[data-editor-save]') as HTMLElement);

    expect(writes('PUT')[0]!.body).toMatchObject({
      source: 'ChatMessage',
      rate: 8,
    });

    expect(rules.find((row) => row.id === 'r1')?.rate).toBe(8);
  });

  it('deletes a rule only after the confirm', async () => {
    await open('rules');
    await click(rowOf('rule', 'ChatMessage'));
    await click(document.body.querySelector('[data-editor-delete]') as HTMLElement);

    expect(writes('DELETE')).toHaveLength(0);

    await click(buttonByText('Delete rule'));

    expect(writes('DELETE').map((call) => call.path_?.ruleId)).toEqual(['r1']);
    expect(names('rule')).toEqual(['Follow']);
  });

  it('shows a rule another dashboard added once the live signal marks the list stale', async () => {
    await open('rules');

    rules = [...rules, rule('r3', 'Raid')];
    await queries.invalidateQueries({ queryKey: earningRulesKey('c1') });
    await settle();

    expect(names('rule')).toContain('Raid');
  });

  it('creates a savings jar with its goal and lists it', async () => {
    await open('jars');
    await click(buttonByText('New jar'));
    await type(field('Jar name'), 'Charity');
    await type(field('Goal'), '500');
    await click(buttonByText('Create jar'));

    expect(writes('POST')[0]!.body).toMatchObject({
      name: 'Charity',
      goalAmount: 500,
      isOpen: true,
    });

    expect(names('jar')).toContain('Charity');
  });

  it('sends the currency icon with the currency form', async () => {
    await open('currency');
    await type(field('Currency name'), 'Nomz');
    await pickImage('Currency icon', 'nomz');
    await click(document.body.querySelector<HTMLElement>('[form="currency-form"]')!);

    expect(writes('PUT')[0]!.body).toMatchObject({ iconUrl: imageLink('nomz') });
  });

  it('keeps the typed currency name when the settings change elsewhere', async () => {
    await open('currency');
    await type(field('Currency name'), 'Nomz');

    config = {
      ...defaultCurrency,
      currencyName: 'crumbs',
      iconUrl: 'https://cdn.example/crumbs.png',
    };

    await queries.invalidateQueries({ queryKey: currencyConfigKey('c1') });
    await settle();

    expect(field('Currency name').value).toBe('Nomz');
    expect(imagePicker('Currency icon').textContent).toContain('https://cdn.example/crumbs.png');
  });

  it('sends a jar icon and take-out cap with the new jar', async () => {
    await open('jars');
    await click(buttonByText('New jar'));
    await type(field('Jar name'), 'Charity');
    await pickImage('Jar icon', 'jar');
    await type(field('Take-out cap per channel'), '40');
    await click(buttonByText('Create jar'));

    expect(writes('POST')[0]!.body).toMatchObject({
      iconUrl: imageLink('jar'),
      maxWithdrawalPerChannel: 40,
    });
  });

  it('invites a channel into a jar with its caps', async () => {
    await open('jars');
    await click(rowOf('jar', 'New camera'));
    await click(document.body.querySelector('[data-jar-invite]') as HTMLElement);
    await pickPerson('[role="dialog"]', 'drift');
    await type(field('Put-in cap per stream'), '25');
    await type(field('Take-out cap'), '10');
    await click(buttonByText('Send invite'));

    expect(writes('POST')[0]!.path).toContain('/jars/{jarId}/invite');
    expect(writes('POST')[0]!.path_?.jarId).toBe('j1');

    expect(writes('POST')[0]!.body).toMatchObject({
      invitedBroadcasterId: 'chan-2',
      role: 'Partner',
      contributionCapPerStream: 25,
      withdrawalCap: 10,
    });
  });

  it('creates a store item with its limits and lists it', async () => {
    await open('catalog');
    await click(buttonByText('New item'));
    await type(field('Item name'), 'Song bump');
    await chooseOption('[data-catalog-effect]', 'pipeline');
    await type(field('Cost'), '300');
    await type(field('Stock'), '5');
    await type(field('Per viewer per stream'), '2');
    await type(field('Sort order'), '3');
    await type(field('Cooldown (seconds)'), '60');
    await pickImage('Item icon', 'hat');
    await click(buttonByText('Save item'));

    expect(writes('POST')[0]!.body).toMatchObject({
      name: 'Song bump',
      sinkType: 'pipeline',
      cost: 300,
      stockLimit: 5,
      maxPerViewerPerStream: 2,
      sortOrder: 3,
      cooldownSeconds: 60,
      cooldownPerUser: false,
      iconUrl: imageLink('hat'),
    });

    expect(names('catalog')).toContain('Song bump');
  });

  const limitedHat = {
    id: 'i1',
    name: 'Hat',
    cost: 5,
    isEnabled: true,
    sinkType: 'command',
    stockLimit: 5,
    maxPerViewerPerStream: 2,
  } as const satisfies (typeof catalog)[number];

  it('takes a limit off a store item when its field is emptied', async () => {
    catalog = [limitedHat];

    await open('catalog');
    await click(rowOf('catalog', 'Hat'));
    await type(field('Stock'), '');
    await type(field('Per viewer per stream'), '');
    await click(buttonByText('Save changes'));

    expect(writes('PATCH')[0]!.body).toMatchObject({
      clearStockLimit: true,
      clearMaxPerViewerPerStream: true,
    });
  });

  it('keeps the limits of a store item when another field changes', async () => {
    catalog = [limitedHat];

    await open('catalog');
    await click(rowOf('catalog', 'Hat'));
    await type(field('Cost'), '8');
    await click(buttonByText('Save changes'));

    expect(writes('PATCH')[0]!.body).toMatchObject({
      cost: 8,
      stockLimit: 5,
      maxPerViewerPerStream: 2,
      clearStockLimit: false,
      clearMaxPerViewerPerStream: false,
    });
  });

  it('shows the command a store item runs when it opens for editing', async () => {
    catalog = [
      {
        id: 'i1',
        name: 'Hat',
        cost: 5,
        isEnabled: true,
        sinkType: 'command',
        target: { kind: 0, id: 'c1' },
      },
    ];

    await open('catalog');
    await click(rowOf('catalog', 'Hat'));

    expect(document.body.querySelector('[data-target-picker]')!.textContent).toContain('!hello');
    // An effect word from before the list stays in view.
    expect(document.body.querySelector('[data-catalog-effect]')!.textContent).toContain('command');
  });

  it('sends a command target when a command is chosen for a store item', async () => {
    Element.prototype.hasPointerCapture = (): boolean => false;
    Element.prototype.releasePointerCapture = (): void => undefined;
    Element.prototype.scrollIntoView = (): void => undefined;

    await open('catalog');
    await click(buttonByText('New item'));
    await type(field('Item name'), 'Hello bump');
    await chooseOption('[data-catalog-effect]', 'pipeline');

    await openTargetPicker();
    await chooseTarget('!hello');
    await settle();
    await click(buttonByText('Save item'));

    expect(writes('POST')[0]!.body).toMatchObject({ target: { kind: 0, id: 'c1' } });
  });

  it('saves a leaderboard with its top places', async () => {
    await open('leaderboards');
    await click(buttonByText('New leaderboard'));
    await type(field('Places shown'), '5');
    await click(buttonByText('Save leaderboard'));

    expect(writes('PUT')[0]!.body).toMatchObject({
      metric: 'balance',
      scope: 'channel',
      period: 'alltime',
      topN: 5,
      isPublic: true,
    });
  });

  it('closes a jar from its switch', async () => {
    await open('jars');
    await click(rowOf('jar', 'New camera').parentElement!.querySelector('button[role="switch"]') as HTMLElement);

    expect(writes('PATCH')[0]!.path_?.jarId).toBe('j1');

    expect(writes('PATCH')[0]!.body).toEqual({
      clearGoalAmount: false,
      clearMaxWithdrawalPerChannel: false,
      isOpen: false,
    });

    expect(jars[0]!.isOpen).toBe(false);
  });

  it('asks the server to remove a goal that was emptied', async () => {
    await open('jars');
    await click(rowOf('jar', 'New camera'));
    await type(field('Goal'), '');
    await click(document.body.querySelector('[data-editor-save]') as HTMLElement);

    expect(writes('PATCH')[0]!.body).toMatchObject({ clearGoalAmount: true });
  });

  it('shows a waiting jar invite and accepts it', async () => {
    invites = [{
      membershipId: 'm1',
      jarName: 'Shared mic',
      ownerChannelName: 'Friend',
    }];

    await open('jars');

    expect(document.body.querySelector('[data-jar-invites]')!.textContent).toContain('Shared mic');

    await click(document.body.querySelector('[data-jar-invite-accept]') as HTMLElement);

    expect(writes('POST')[0]!.path).toContain('/accept');
    expect(writes('POST')[0]!.path_?.membershipId).toBe('m1');
  });

  it('changes a jar in the editor and counts nothing unsaved after the save', async () => {
    await open('jars');
    await click(rowOf('jar', 'New camera'));
    await type(field('Jar name'), 'New lens');
    await type(field('Goal'), '900');

    expect(document.body.querySelector('[data-unsaved]')!.textContent).toBe('Unsaved changes');

    await click(document.body.querySelector('[data-editor-save]') as HTMLElement);

    expect(writes('PATCH')[0]!.body).toMatchObject({ name: 'New lens', goalAmount: 900 });
    expect(names('jar')).toEqual(['New lens']);
    expect(document.body.querySelector('[data-unsaved]')!.textContent).toBe('');
  });

  it('hides a leaderboard from its switch and keeps the rest of it', async () => {
    const board = {
      id: 'b1',
      metric: 'earned',
      scope: 'channel',
      period: 'weekly',
      topN: 7,
      isPublic: true,
      jarId: null,
    };

    boards = [board];

    await open('leaderboards');
    await click(rowOf('leaderboard', 'b1').parentElement!.querySelector('button[role="switch"]') as HTMLElement);

    expect(writes('PUT')[0]!.body).toEqual({ ...board, isPublic: false });
  });

  it.each([
    ['en', 'Visible to viewers'],
    ['nl', 'Zichtbaar voor kijkers'],
  ] as const)('names the viewer switch the same in the editor and the dialog (%s)', async (locale, label) => {
    const before = i18n.global.locale.value;

    i18n.global.mergeLocaleMessage('nl', nl);
    i18n.global.locale.value = locale;

    boards = [
      {
        id: 'b1',
        metric: 'earned',
        scope: 'channel',
        period: 'weekly',
        topN: 7,
        isPublic: true,
        jarId: null,
      },
    ];

    try {
      await open('leaderboards');
      await click(rowOf('leaderboard', 'b1'));

      expect(document.body.querySelector('[data-leaderboard-editor]')!.textContent).toContain(label);

      await click(document.body.querySelector('[data-slot="page-create"] button') as HTMLElement);

      expect(document.body.querySelector('[role="dialog"]')!.textContent).toContain(label);
    } finally {
      i18n.global.locale.value = before;
    }
  });

  it('deletes a jar only after the confirm', async () => {
    await open('jars');
    await click(rowOf('jar', 'New camera'));
    await click(document.body.querySelector('[data-editor-delete]') as HTMLElement);

    expect(writes('DELETE')).toHaveLength(0);

    await click(buttonByText('Delete jar'));

    expect(names('jar')).toEqual([]);
  });
});

describe('Economy list actions', () => {
  it.each(['rules', 'jars', 'catalog', 'leaderboards'])(
    'draws the %s create button as the page create button, the one primary action',
    async (view) => {
      await open(view);

      const create = document.body.querySelector('[data-slot="page-create"] button');

      expect(create).not.toBeNull();
      expect(create?.getAttribute('data-variant')).toBe('default');
    },
  );
});

describe('Economy balances tab', () => {
  it('puts the search in the panel header, like Commands and Pipelines', async () => {
    await open('balances');

    const header = document.body.querySelector('[data-slot="panel-card"] header');

    expect(header?.querySelector('input[type="search"], input')).not.toBeNull();
  });

  it('lists every wallet with its balance', async () => {
    await open('balances');

    expect(names('account')).toEqual(['Alice', 'Bob']);
    expect(rowOf('account', 'Alice').textContent).toContain('120');

    expect(
      rowOf('account', 'Bob').parentElement!.querySelector('button[role="switch"]')?.getAttribute('aria-checked'),
    ).toBe('true');
  });

  it('freezes a wallet from its switch', async () => {
    await open('balances');
    await click(rowOf('account', 'Alice').parentElement!.querySelector('button[role="switch"]') as HTMLElement);

    expect(writes('POST')[0]!.path).toContain('/economy/accounts/{viewerUserId}/freeze');
    expect(writes('POST')[0]!.path_?.viewerUserId).toBe('u1');
    expect(writes('POST')[0]!.body).toEqual({ frozen: true });
    expect(accounts[0]!.isFrozen).toBe(true);
  });

  it('adjusts a balance with an amount and a reason', async () => {
    await open('balances');
    await click(rowOf('account', 'Alice'));
    await type(field(en.dashboard.economy.balances.dialog.amount), '-20');
    await type(field(en.dashboard.economy.balances.dialog.reason), 'Chat bug refund');
    await click(buttonByText(en.dashboard.economy.balances.dialog.save));

    expect(writes('POST')[0]!.path).toContain('/economy/accounts/{viewerUserId}/adjust');
    expect(writes('POST')[0]!.path_?.viewerUserId).toBe('u1');
    expect(writes('POST')[0]!.body).toMatchObject({ amount: -20, reason: 'Chat bug refund' });
    expect(accounts[0]!.balance).toBe(100);
  });

  it('refuses an adjustment with no reason or a zero amount', async () => {
    await open('balances');
    await click(rowOf('account', 'Alice'));
    await type(field(en.dashboard.economy.balances.dialog.amount), '0');
    await click(buttonByText(en.dashboard.economy.balances.dialog.save));

    expect(writes('POST')).toHaveLength(0);
    expect(document.body.textContent).toContain(en.dashboard.economy.balances.dialog.invalid);
  });

  it('sends the search text to the server', async () => {
    await open('balances');
    await type(field(en.dashboard.economy.balances.search), 'Bob');
    await new Promise((done) => setTimeout(done, 350));
    await settle();

    expect(searches.at(-1)).toBe('Bob');
    expect(names('account')).toEqual(['Bob']);
  });

  it('hides the tab without the accounts read key', async () => {
    access.held = ['economy:jars:read'];

    await open('jars');

    expect(tabLabels()).toEqual([en.dashboard.economy.tabs.jars]);
  });

  it('shows no adjust or freeze control for read-only keys', async () => {
    access.held = ['economy:accounts:read'];

    await open('balances');

    expect(names('account')).toEqual(['Alice', 'Bob']);

    await click(rowOf('account', 'Alice'));

    expect(present('[data-account-editor]')).toBe(true);
    expect(present('[data-account-adjust], [data-editor-save], [role="switch"]')).toBe(false);
  });
});

// Stoney 2026-12-06: "i asked for 1 uniform ui" and "consistency!! don't make me ask again". Commands is the model.
describe('Economy tabs laid out like Commands', () => {
  it.each([
    ['balances', 'account', 'Alice'],
    ['catalog', 'catalog', 'Hat'],
    ['rules', 'rule', 'Chat'],
    ['jars', 'jar', 'New camera'],
    ['leaderboards', 'leaderboard', 'Balance'],
  ])('gives %s a sort, a search, rows with only a switch, and an editor beside them', async (tab, kind, name) => {
    // Two rows in every list: a list of one has nothing to sort, so it shows no sort.
    const hat: Row = {
      id: 'i1',
      name: 'Hat',
      cost: 5,
      isEnabled: true,
    };

    const board: Row = {
      id: 'b1',
      metric: 'balance',
      scope: 'channel',
      period: 'alltime',
      topN: 10,
      isPublic: true,
    };

    catalog = [hat, { ...hat, id: 'i2', name: 'Zebra' }];
    boards = [board, { ...board, id: 'b2', metric: 'earned' }];
    jars = [jar('j1', 'New camera'), jar('j2', 'New lens')];

    await open(tab);

    const rows = [...document.body.querySelectorAll<HTMLElement>(`[data-${kind}-row]`)];
    const row = rows.find((candidate) => candidate.textContent.includes(name)) as HTMLElement;
    const controls = [...row.parentElement!.querySelectorAll<HTMLElement>('button')];

    expect(row.textContent).toContain(name);
    expect(controls.map((control) => control.getAttribute('role'))).toEqual([null, 'switch']);
    expect(present('[data-list-sort]')).toBe(true);
    expect(present('[data-slot="panel-card"] header input')).toBe(true);
    expect(present(`[data-${kind}-editor]`)).toBe(false);

    await click(row);

    expect(present(`[data-${kind}-editor] [data-editor-save]`)).toBe(true);
  });
});
