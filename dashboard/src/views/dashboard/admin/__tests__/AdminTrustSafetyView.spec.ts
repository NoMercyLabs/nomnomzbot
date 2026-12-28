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

import { queryClient } from '@/api/queryClient';
import { i18n } from '@/i18n';
import { adminHandlers } from '@/realtime/admin';
import { dashboardRoutes } from '@/router/dashboard';

import AdminTrustSafetyView from '../AdminTrustSafetyView.vue';
import en from '../i18n/en.json';
import { dashboardAdminTrustSafetyRoute } from '../route';

type Options = {
  params?: { query?: Record<string, unknown>; path?: Record<string, unknown> };
  body?: unknown;
};
type Call = {
  method: string;
  path: string;
  options?: Options;
};

const calls: Call[] = [];

const people = [
  {
    userId: '01HZ0000000000000000000001',
    username: 'spamlord',
    displayName: 'SpamLord',
    platform: 'twitch',
    twitchUserId: '1234',
    isPlatformPrincipal: false,
    isAnonymized: false,
  },
  {
    userId: '01HZ0000000000000000000002',
    username: 'otherone',
    displayName: 'OtherOne',
    platform: 'twitch',
    twitchUserId: '9999',
    isPlatformPrincipal: false,
    isAnonymized: false,
  },
];

// The signed-in admin holds every platform key, so every action button shows.
const held = vi.hoisted(() => ({
  keys: null as string[] | null,
  queueTotal: 1,
  previewFails: false,
  // What still bans the account after an overturn, and the channels a lift left banned.
  heldBy: null as string | null,
  heldChannels: 0,
}));

const toasts = vi.hoisted(() => [] as string[]);

vi.mock('vue-sonner', () => ({
  toast: {
    success: (message: string): void => {
      toasts.push(message);
    },
  },
}));

vi.mock('@/composables/usePlatformCan', () => ({
  usePlatformCan: () => ({
    known: { value: true },
    can: (key: string) => held.keys === null || held.keys.includes(key),
  }),
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string, options?: Options) => {
      calls.push({
        method: 'GET',
        path,
        options,
      });

      if (path.endsWith('/support/people'))
        return {
          data: {
            data: people.filter((person) =>
              person.username.includes(String(options?.params?.query?.search)),
            ),
          },
          response: { status: 200, ok: true },
        };

      if (path.endsWith('/review-queue'))
        return {
          data: {
            total: held.queueTotal,
            data: [
              {
                detectionId: 'd1',
                broadcasterId: 'b1',
                channelName: 'Stoney_Eagle',
                subjectDisplayName: 'SpamLord',
                reason: 'link flood',
                subjectPlatformUserId: '555',
                provider: 'kick',
                confidence: 'High',
                outcome: 'DeleteAndQueue',
                messageText: 'buy followers now',
                detectedAt: '2026-10-18T10:00:00Z',
                reversalPreview: 'Unbans SpamLord in Stoney_Eagle',
              },
            ],
          },
          response: { status: 200, ok: true },
        };

      if (path.endsWith('/cross-tenant-signals'))
        return {
          data: {
            data: [
              {
                provider: 'youtube',
                subjectPlatformUserId: '777',
                subjectDisplayName: 'SpamLord',
                tenantCount: 3,
                detectionCount: 7,
                hits: [],
              },
            ],
          },
          response: { status: 200, ok: true },
        };

      if (path.endsWith('/network-blocks/preview') && held.previewFails)
        return {
          error: { status: 404, detail: 'No such account' },
          response: { status: 404, ok: false },
        };

      if (path.endsWith('/network-blocks/preview'))
        return {
          data: {
            data: {
              targetDisplayName: 'SpamLord',
              tenantCount: 4,
              tenants: [],
            },
          },
          response: { status: 200, ok: true },
        };

      return {
        data: {
          data: [
            {
              id: 'blk1',
              targetDisplayName: 'BadActor',
              targetTwitchUserId: '99',
              status: 'partial',
              appliedAt: '2026-10-17T09:00:00Z',
              tenantCount: 5,
              channelCount: 5,
              heldChannelCount: held.heldChannels,
            },
          ],
        },
        response: { status: 200, ok: true },
      };
    },
    POST: async (path: string, options?: Options) => {
      calls.push({
        method: 'POST',
        path,
        options,
      });

      const data = path.endsWith('/overturn')
        ? { heldBy: held.heldBy }
        : undefined;

      return { data: { data }, response: { status: 200, ok: true } };
    },
  },
}));

let mounted: VueWrapper | null = null;
let pinia: Pinia;

beforeEach(() => {
  calls.length = 0;
  held.keys = null;
  held.queueTotal = 1;
  held.previewFails = false;
  held.heldBy = null;
  held.heldChannels = 0;
  toasts.length = 0;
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
  // The account search waits for a pause of 300 ms in the typing.
  await new Promise((done) => setTimeout(done, 350));
  await flushPromises();
};

async function open(): Promise<void> {
  mounted = mount(AdminTrustSafetyView, {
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

async function typeReason(reason: string): Promise<void> {
  const input = document.body.querySelector<HTMLInputElement>('[data-justification]')!;

  input.value = reason;
  input.dispatchEvent(new Event('input'));
  await settle();
}

async function giveReason(reason: string): Promise<void> {
  await typeReason(reason);
  document.body.querySelector<HTMLElement>('[data-reason-open]')!.click();
  await settle();
}

// The operator finds the account by name; no step asks for an id.
async function chooseTarget(search: string, label: string): Promise<void> {
  const input = document.body.querySelector<HTMLInputElement>(
    '[data-block-target] [data-person-search]',
  )!;

  input.value = search;
  input.dispatchEvent(new Event('input'));
  await settle();

  const option = [...document.body.querySelectorAll<HTMLElement>('[data-person-option]')].find(
    (node) => node.textContent?.includes(label),
  )!;

  option.click();
  await settle();
}

async function clearTarget(): Promise<void> {
  document.body.querySelector<HTMLElement>('[data-block-target] [data-person-clear]')!.click();
  await settle();
}

const text = (): string => document.body.textContent ?? '';
const byText = (selector: string, label: string): HTMLElement | undefined =>
  [...document.body.querySelectorAll<HTMLElement>(selector)].find(
    (node) => node.textContent?.trim() === label,
  );

describe('AdminTrustSafetyView', () => {
  it('reads nothing until the operator states a reason, then sends it with every read', async () => {
    await open();

    expect(calls).toHaveLength(0);

    await giveReason('weekly review');

    const reads = calls.filter((call) => call.method === 'GET');

    expect(reads.map((call) => call.path.split('/').pop()).sort()).toEqual([
      'cross-tenant-signals',
      'network-blocks',
      'review-queue',
    ]);

    expect(
      reads.every((call) => call.options?.params?.query?.justification === 'weekly review'),
    ).toBe(true);

    expect(document.body.querySelectorAll('[data-review-row]')).toHaveLength(1);
    expect(document.body.querySelectorAll('[data-signal-row]')).toHaveLength(1);
    expect(document.body.querySelectorAll('[data-block-row]')).toHaveLength(1);
  });

  it('shows what an overturn reverses before it posts, then posts with the reason', async () => {
    await open();
    await giveReason('weekly review');
    byText('[data-review-row] button', 'Overturn')!.click();
    await settle();

    expect(text()).toContain('Unbans SpamLord in Stoney_Eagle');
    expect(calls.some((call) => call.method === 'POST')).toBe(false);

    byText('[role="dialog"] button', 'Overturn')!.click();
    await settle();

    const post = calls.find((call) => call.method === 'POST')!;

    expect(post.path).toBe(
      '/api/v{version}/admin/trust-safety/review-queue/{detectionId}/overturn',
    );

    expect(post.options?.params?.path?.detectionId).toBe('d1');
    expect(post.options?.params?.query?.justification).toBe('weekly review');
  });

  it.each([
    ['mass_ban', 'The account stays banned: a mass ban still holds it.'],
    ['network_nuke', 'The account stays banned: a network nuke still holds it.'],
  ])('says after an overturn that %s still holds the account', async (holder, sentence) => {
    held.heldBy = holder;
    await open();
    await giveReason('weekly review');
    byText('[data-review-row] button', 'Overturn')!.click();
    await settle();
    byText('[role="dialog"] button', 'Overturn')!.click();
    await settle();

    expect(toasts).toEqual([sentence]);
  });

  it('says nothing about a ban when the overturned account is free', async () => {
    await open();
    await giveReason('weekly review');
    byText('[data-review-row] button', 'Overturn')!.click();
    await settle();
    byText('[role="dialog"] button', 'Overturn')!.click();
    await settle();

    expect(toasts).toEqual([]);
  });

  it('says on a block how many channels kept the account banned', async () => {
    held.heldChannels = 2;
    await open();
    await giveReason('weekly review');

    expect(document.body.querySelector('[data-block-row]')!.textContent).toContain(
      'The account stayed banned in 2 channels: a mass ban or network nuke held it there.',
    );
  });

  it('warns in both dialogs that a held account stays banned', async () => {
    await open();
    await giveReason('weekly review');
    byText('[data-review-row] button', 'Overturn')!.click();
    await settle();

    expect(text()).toContain('A mass ban or network nuke that holds the account keeps it banned.');

    byText('[role="dialog"] button', 'Cancel')!.click();
    await settle();
    byText('[data-block-row] button', 'Lift')!.click();
    await settle();

    expect(text()).toContain('unless a mass ban or network nuke holds it there.');
  });

  it('names the channels a lift restores before it posts', async () => {
    await open();
    await giveReason('appeal accepted');
    byText('[data-block-row] button', 'Lift')!.click();
    await settle();

    expect(text()).toContain('5 channels');

    byText('[role="dialog"] button', 'Lift block')!.click();
    await settle();

    const post = calls.find((call) => call.method === 'POST')!;

    expect(post.path).toBe('/api/v{version}/admin/trust-safety/network-blocks/{blockId}/lift');
    expect(post.options?.params?.path?.blockId).toBe('blk1');
  });

  it('names the account in the title of the overturn, lift and apply dialogs', async () => {
    await open();
    await giveReason('weekly review');

    const dialogTitle = (): string =>
      document.body.querySelector('[role="dialog"] [data-slot="dialog-title"], [role="dialog"] h2')
        ?.textContent ?? '';

    byText('[data-review-row] button', 'Overturn')!.click();
    await settle();

    expect(dialogTitle()).toBe('Overturn the action on SpamLord');
    byText('[role="dialog"] button', 'Cancel')!.click();
    await settle();

    byText('[data-block-row] button', 'Lift')!.click();
    await settle();

    expect(dialogTitle()).toBe('Lift the block on BadActor');
    byText('[role="dialog"] button', 'Cancel')!.click();
    await settle();

    await chooseTarget('spam', 'SpamLord');
    byText('button', 'Preview block')!.click();
    await settle();
    byText('button', 'Apply block')!.click();
    await settle();

    expect(dialogTitle()).toBe('Apply a block to SpamLord');
    expect(calls.some((call) => call.method === 'POST')).toBe(false);
  });

  it('previews the blast radius and applies with exactly that confirmed count', async () => {
    await open();
    await giveReason('cross-tenant abuse');

    await chooseTarget('spam', 'SpamLord');
    byText('button', 'Preview block')!.click();
    await settle();

    expect(text()).toContain('4 channels');

    byText('button', 'Apply block')!.click();
    await settle();
    byText('[role="dialog"] button', 'Apply block')!.click();
    await settle();

    const post = calls.find((call) => call.method === 'POST')!;

    expect(post.path).toBe('/api/v{version}/admin/trust-safety/network-blocks');

    // Exactly these: a `reason` would show the audit text to moderators as the ban reason on Twitch.
    expect(post.options?.body).toEqual({
      targetTwitchUserId: '1234',
      justification: 'cross-tenant abuse',
      confirmedTenantCount: 4,
    });
  });

  it('reads nothing while a reason is typed, and closes when the reason changes after Open', async () => {
    await open();

    const reason = 'checking a report of a raid !!';

    for (let length = 1; length <= reason.length; length += 1) {
      const input = document.body.querySelector<HTMLInputElement>('[data-justification]')!;

      input.value = reason.slice(0, length);
      input.dispatchEvent(new Event('input'));
    }

    await settle();

    expect(calls).toHaveLength(0);
    expect(document.body.querySelector('[data-block-target]')).toBeNull();

    await giveReason(reason);

    expect(calls.length).toBeGreaterThan(0);
    expect(document.body.querySelector('[data-block-target]')).not.toBeNull();

    const before = calls.length;

    await typeReason('another case');

    expect(calls).toHaveLength(before);
    expect(document.body.querySelector('[data-review-row]')).toBeNull();
  });

  it('hides Apply block once the target is edited after the preview', async () => {
    await open();
    await giveReason('cross-tenant abuse');

    await chooseTarget('spam', 'SpamLord');
    byText('button', 'Preview block')!.click();
    await settle();

    expect(byText('button', 'Apply block')).toBeDefined();

    await clearTarget();
    await chooseTarget('other', 'OtherOne');

    expect(byText('button', 'Apply block')).toBeUndefined();
    expect(text()).not.toContain('4 channels');
  });

  it('loads only the panels the admin holds a key for', async () => {
    held.keys = ['trust-safety:review'];
    await open();
    await giveReason('weekly review');

    const reviewOnly = calls
      .filter((call) => call.method === 'GET')
      .map((call) => call.path.split('/').pop());

    expect(reviewOnly).not.toContain('network-blocks');
    expect(document.body.querySelectorAll('[data-block-row]')).toHaveLength(0);
    expect(document.body.querySelector('[data-block-target]')).toBeNull();
    expect(document.body.querySelectorAll('[data-review-row]')).toHaveLength(1);

    mounted?.unmount();
    document.body.innerHTML = '';
    queryClient.clear();
    calls.length = 0;
    held.keys = ['network:block:manage'];
    await open();
    await giveReason('weekly review');

    const blocksOnly = calls
      .filter((call) => call.method === 'GET')
      .map((call) => call.path.split('/').pop());

    expect(blocksOnly).toEqual(['network-blocks']);
    expect(document.body.querySelectorAll('[data-review-row]')).toHaveLength(0);
  });

  it('opens the profile from user names and shows detection details translated', async () => {
    await open();
    await giveReason('weekly review');

    const row = document.body.querySelector('[data-review-row]')!;

    expect(row.querySelector('[data-user="555"]')).not.toBeNull();
    expect(row.textContent).toContain('High confidence');
    expect(row.textContent).toContain('Deleted and queued');
    expect(row.textContent).toContain('buy followers now');
    expect(row.textContent).not.toContain('DeleteAndQueue');

    const block = document.body.querySelector('[data-block-row]')!;

    expect(block.querySelector('[data-user="99"]')).not.toBeNull();
    expect(block.textContent).toContain('Partly applied');
  });

  it.each([
    ['555', 'kick'],
    ['777', 'youtube'],
  ])('the name of person %s opens the profile on %s', async (id, platform) => {
    await open();
    await giveReason('weekly review');

    const name = document.body.querySelector<HTMLElement>(`[data-user="${id}"]`);

    expect(name?.dataset.userPlatform).toBe(platform);
  });

  it('lists reviews, signals and blocks as SummaryRows inside RowGroups, each with its name and actions', async () => {
    await open();
    await giveReason('weekly review');

    for (const hook of ['[data-review-row]', '[data-signal-row]', '[data-block-row]']) {
      const row = document.body.querySelector<HTMLElement>(hook)!;
      const body = row.querySelector<HTMLElement>('[data-slot="summary-row-body"]')!;

      expect(row.parentElement!.className).toContain('rounded-xl');
      expect(body.querySelector('[data-slot="summary-row-title"]')!.textContent!.trim()).not.toBe('');
    }

    const trailing = (hook: string) =>
      document.body.querySelector(`${hook} [data-slot="summary-row-trailing"]`)!.textContent;

    expect(trailing('[data-review-row]')).toContain('Overturn');
    expect(trailing('[data-block-row]')).toContain('Lift');
    expect(document.body.querySelector('[data-signal-row] [data-slot="summary-row-trailing"] button')!.getAttribute('aria-expanded')).toBe('false');
    expect(document.body.querySelector('ul.divide-y')).toBeNull();
  });

  it('keeps the two review actions as quiet siblings; only the network block is destructive', async () => {
    await open();
    await giveReason('weekly review');

    const overturn = byText('[data-review-row] button', 'Overturn')!;
    const confirm = byText('[data-review-row] button', 'Keep action')!;

    expect(overturn.getAttribute('data-variant')).toBe('outline');
    expect(confirm.getAttribute('data-variant')).toBe('outline');

    overturn.click();
    await settle();

    expect(byText('[role="dialog"] button', 'Overturn')!.getAttribute('data-variant')).toBe(
      'default',
    );

    byText('[role="dialog"] button', 'Cancel')!.click();
    await settle();

    await chooseTarget('spam', 'SpamLord');
    byText('button', 'Preview block')!.click();
    await settle();
    byText('button', 'Apply block')!.click();
    await settle();

    expect(byText('[role="dialog"] button', 'Apply block')!.getAttribute('data-variant')).toBe(
      'destructive',
    );
  });

  it('puts the account and the channel in separate elements so the names never glue', async () => {
    await open();
    await giveReason('weekly review');

    const line = document.body.querySelector('[data-review-row] [data-slot="summary-row-title"] > span')!;
    const channel = line.querySelector('span.text-muted-foreground')!;

    expect(channel.textContent).toBe('Stoney_Eagle');
    expect(line.className).toContain('gap-1.5');
  });

  it('reloads the desk when the hub says another operator changed it', () => {
    const invalidate = vi.fn<(filter: { queryKey: string[] }) => void>();
    const handler = adminHandlers.find((entry) => entry.event === 'ReceiveTrustSafetyChanged')!;

    handler.handle(
      { queries: { invalidateQueries: invalidate } as unknown as QueryClient, channelId: null },
      {
        area: 'review',
        action: 'overturned',
        subjectId: 'd1',
      } as never,
    );

    expect(invalidate).toHaveBeenCalledWith({ queryKey: ['admin', 'trust-safety'] });
  });

  it('says so when the preview fails instead of showing nothing', async () => {
    held.previewFails = true;
    await open();
    await giveReason('cross-tenant abuse');

    await chooseTarget('spam', 'SpamLord');
    byText('button', 'Preview block')!.click();
    await settle();

    const alert = document.body.querySelector('[data-preview-error]');

    expect(alert?.getAttribute('role')).toBe('alert');
    expect(alert?.textContent).toContain('The preview did not load');
    expect(byText('button', 'Apply block')).toBeUndefined();

    await clearTarget();
    await chooseTarget('other', 'OtherOne');

    expect(document.body.querySelector('[data-preview-error]')).toBeNull();
  });

  it('scrolls the page body on a phone and stretches the left column on a desktop', async () => {
    await open();
    await giveReason('weekly review');

    const body = document.body.querySelector('[data-page-body]')!;
    const grid = body.querySelector('[data-trust-grid]')!;

    expect(body.className).toContain('overflow-y-auto');
    expect(grid.className).not.toContain('items-start');
  });

  it('pages the review queue past the first 50 rows', async () => {
    held.queueTotal = 120;
    await open();
    await giveReason('weekly review');

    expect(text()).toContain('Page 1 of 3');

    byText('button', 'Next')!.click();
    await settle();

    const queueReads = calls.filter((call) => call.path.endsWith('/review-queue'));

    expect(queueReads.at(-1)?.options?.params?.query?.Page).toBe(2);
    expect(text()).toContain('Page 2 of 3');
  });

  it('shows no pager when the queue fits one page', async () => {
    await open();
    await giveReason('weekly review');

    expect(text()).not.toContain('Page 1 of');
  });

  it('registers an admin-only route', () => {
    const children = dashboardRoutes.children ?? [];
    const registered = children.find((route) => route.name === 'dashboard-admin-trust-safety');

    expect(registered?.path).toBe('admin/trust-safety');
    expect(registered?.meta?.comingSoon).toBeUndefined();
    expect(registered?.beforeEnter).toBe(dashboardAdminTrustSafetyRoute.beforeEnter);
  });
});
