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

import { queryClient } from '@/api/queryClient';
import { i18n } from '@/i18n';

import AdminChannelConsoleView from '../AdminChannelConsoleView.vue';
import en from '../i18n/en.json';
import nl from '../i18n/nl.json';

type Options = { params?: { path?: Record<string, string>; query?: Record<string, unknown> } };

const sections: string[] = [];

const detail = {
  id: 't1',
  name: 'anda_six',
  twitchChannelId: '1',
  status: 'active',
  suspendedReason: null,
  billingTierKey: 'pro',
  deploymentMode: 'saas',
  ownerUserId: 'u1',
  ownerDisplayName: 'Anda_Six',
  membershipCount: 4,
  createdAt: '2026-06-29T10:00:00Z',
};

vi.mock('@/composables/usePlatformCan', () => ({
  usePlatformCan: () => ({ known: { value: true }, can: () => true }),
}));

vi.mock('@/api/client', () => {
  const answer = (path: string, options?: Options): Record<string, unknown> => {
    if (path.endsWith('/diagnostics')) {
      sections.push(String(options?.params?.query?.sections));

      return {
        data: {
          data: {
            broadcasterId: 't1',
            summary: { channelName: 'anda_six', isLive: false },
            dispatch: [
              {
                dispatchedAt: '2026-10-30T10:00:00Z',
                triggerType: 'stream.online',
                status: 'failed',
                error: 'Missing Access',
              },
              {
                dispatchedAt: '2026-10-30T09:00:00Z',
                triggerType: 'stream.online',
                status: 'sent',
                error: null,
              },
            ],
            eventSub: [
              {
                id: 'e1',
                eventType: 'channel.ban',
                version: '1',
                transport: 'conduit',
                status: 'failed',
                enabled: true,
                lastError: 'subscription missing proper authorization',
                updatedAt: '2026-10-30T10:00:00Z',
              },
              {
                id: 'e2',
                eventType: 'channel.follow',
                version: '2',
                transport: 'conduit',
                status: 'enabled',
                enabled: true,
                updatedAt: '2026-10-30T09:00:00Z',
              },
            ],
            moderation: [
              {
                detectedAt: '2026-10-30T10:00:00Z',
                provider: 'twitch',
                signals: 'promo-shape',
                confidence: 'Low',
                tier: 'Untrusted',
                outcome: 'Flag',
                wouldHaveBeen: 'Flag',
                wasDryRun: true,
                reason: 'Promo shape from a new account',
                overturned: false,
              },
            ],
          },
        },
      };
    }

    if (path.endsWith('/admin/tenants/{broadcasterId}'))
      return { data: { data: detail } };

    return { data: { data: {} } };
  };

  const handle = async (path: string, options?: Options) => ({
    ...answer(path, options),
    response: { status: 200, ok: true },
  });

  return {
    client: {
      use: () => undefined,
      GET: (path: string, options?: Options) => handle(path, options),
      POST: (path: string, options?: Options) => handle(path, options),
      PUT: (path: string, options?: Options) => handle(path, options),
      DELETE: (path: string, options?: Options) => handle(path, options),
    },
  };
});

let mounted: VueWrapper | null = null;
let pinia: Pinia;

beforeEach(() => {
  localStorage.clear();
  sections.length = 0;
  pinia = createPinia();
  setActivePinia(pinia);
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  queryClient.clear();
  vi.restoreAllMocks();
});

async function open(start: string): Promise<void> {
  const blank = { template: '<div />' };
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/app/admin/tenants',
        name: 'dashboard-admin-tenants',
        component: blank,
      },
      {
        path: '/app/admin/channels/:channelId/:tab?',
        name: 'dashboard-admin-channels-console',
        component: AdminChannelConsoleView,
      },
    ],
  });

  await router.push(start);

  mounted = mount(AdminChannelConsoleView, {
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

const rows = (name: string): HTMLElement[] => [
  ...document.body.querySelectorAll<HTMLElement>(`[data-${name}-row]`),
];

describe('Dispatch tab', () => {
  it('asks for the dispatch section and marks only the failed dispatch with its error', async () => {
    await open('/app/admin/channels/t1/dispatch');

    expect(sections).toContain('dispatch');
    expect(rows('dispatch')).toHaveLength(2);
    expect(rows('dispatch')[0]!.textContent).toContain('Missing Access');
    expect(rows('dispatch')[0]!.textContent).toContain('Failed');
    expect(rows('dispatch')[1]!.textContent).toContain('Sent');
    expect(document.body.querySelectorAll('[data-dispatch-row] [data-tone="bad"]')).toHaveLength(1);
  });
});

describe('Twitch events tab', () => {
  it('asks for the eventsub section and marks only the failed subscription with its error', async () => {
    await open('/app/admin/channels/t1/eventsub');

    expect(sections).toContain('eventsub');
    expect(rows('eventsub')).toHaveLength(2);
    expect(rows('eventsub')[0]!.textContent).toContain('subscription missing proper authorization');
    expect(document.body.querySelectorAll('[data-eventsub-row] [data-tone="bad"]')).toHaveLength(1);
  });
});

describe('Moderation tab', () => {
  it('asks for the moderation section and shows signals, tier, outcome, reason and the dry-run note', async () => {
    await open('/app/admin/channels/t1/moderation');

    const row = rows('moderation')[0]!;

    expect(sections).toContain('moderation');
    expect(rows('moderation')).toHaveLength(1);
    expect(row.textContent).not.toContain('promo-shape');
    expect(row.textContent).toContain('Untrusted');
    expect(row.textContent).toContain('Flag (Low)');
    expect(row.textContent).toContain('Promo shape from a new account');
    expect(row.textContent).toContain('Dry run. It would have been: Flag.');
  });
});

describe('Tab names', () => {
  it('has an English and a Dutch name for each new tab', () => {
    expect(en.dashboard.admin.console.tabs.moderation).toBeTruthy();
    expect(en.dashboard.admin.console.tabs.dispatch).toBeTruthy();
    expect(nl.dashboard.admin.console.tabs.moderation).toBeTruthy();
    expect(nl.dashboard.admin.console.tabs.dispatch).toBeTruthy();
  });
});
