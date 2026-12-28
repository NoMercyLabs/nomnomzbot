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
import { computed } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import { i18n } from '@/i18n';

import en from '../i18n/en.json';
import SpamCatchesView from '../SpamCatchesView.vue';

type Row = Record<string, unknown>;
type Answer = {
  data?: unknown;
  error?: unknown;
  response: { ok: boolean; status: number };
};

const reason = 'Twitch says you are not a moderator here.';
const undoneAt = '2026-12-28T10:00:00Z';

const calls = vi.hoisted(() => [] as string[]);
const server = vi.hoisted(() => ({
  detections: [] as Record<string, unknown>[],
  blocks: [] as Record<string, unknown>[],
  refuses: false,
  // The accounts Twitch keeps banned when a group is restored.
  stuck: [] as string[],
  // What still bans an account after its undo, by detection id or username.
  holders: {} as Record<string, string>,
}));

// Outside world only: the server's four spam-catch endpoints over rows in memory.
vi.mock('@/api/client', () => ({
  client: {
    use: (): undefined => undefined,
    GET: async (path: string): Promise<Answer> => ({
      data: { data: path.endsWith('/detections')
        ? server.detections
        : server.blocks },
      response: { ok: true, status: 200 },
    }),
    POST: async (
      path: string,
      init: { params: { path: { detectionId?: string; batchId?: string } } },
    ): Promise<Answer> => {
      const { detectionId, batchId } = init.params.path;

      calls.push(`${path.split('/').at(-1)} ${detectionId ?? batchId}`);

      if (server.refuses)
        return { error: { detail: reason }, response: { ok: false, status: 400 } };

      if (detectionId !== undefined) {
        server.detections = server.detections.map((row) =>
          row.id === detectionId
            ? {
                ...row,
                overturnedAt: undoneAt,
                heldBy: server.holders[detectionId] ?? null,
              }
            : row);

        return { data: {}, response: { ok: true, status: 200 } };
      }

      server.blocks = server.blocks.map((row) =>
        row.batchId === batchId && !server.stuck.includes(String(row.subjectUsername))
          ? {
              ...row,
              restoredAt: undoneAt,
              heldBy: server.holders[String(row.subjectUsername)] ?? null,
            }
          : row);

      const group = server.blocks.filter((row) => row.batchId === batchId);
      const failed = group.filter((row) => row.restoredAt === null).length;
      const held = group.filter((row) => row.heldBy !== null).length;

      return {
        data: { data: {
          restored: group.length - failed,
          failed,
          held,
          refusalReason: failed > 0
            ? reason
            : null,
        } },
        response: { ok: true, status: 200 },
      };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: computed(() => 'c1') }),
}));

vi.mock('@/composables/useCan', () => ({
  useCan: () => ({ can: () => true }),
}));

const detection = (id: string, changes: Row = {}): Row => ({
  id,
  subjectPlatformUserId: `user-${id}`,
  subjectDisplayName: `Viewer ${id}`,
  provider: 'twitch',
  messageId: `message-${id}`,
  messageText: 'free followers here',
  signals: 'SellingAudience',
  confidence: 'High',
  tier: 'Untrusted',
  outcome: 'DeleteAndEscalate',
  wouldHaveBeen: 'DeleteAndEscalate',
  wasDryRun: false,
  reason: 'High confidence',
  overturnedAt: null,
  detectedAt: '2026-12-28T09:00:00Z',
  heldBy: null,
  ...changes,
});

const block = (batchId: string, name: string): Row => ({
  id: `${batchId}-${name}`,
  batchId,
  subjectPlatformUserId: `user-${name}`,
  subjectUsername: name,
  indicators: 'KnownBotId,GeneratedHandlePattern',
  batchExamined: 40,
  restoredAt: null,
  blockedAt: '2026-12-28T09:00:00Z',
  wasDryRun: false,
  heldBy: null,
});

let wrapper: VueWrapper | undefined;

async function open(view?: string): Promise<VueWrapper> {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/app/settings/spam-catches', component: SpamCatchesView }],
  });

  await router.push({ path: '/app/settings/spam-catches', query: { view } });
  await router.isReady();

  wrapper = mount(SpamCatchesView, {
    attachTo: document.body,
    global: { plugins: [i18n, router, createPinia(), [VueQueryPlugin, { queryClient: queries }]] },
  });

  await flushPromises();

  return wrapper;
}

beforeEach(() => {
  i18n.global.mergeLocaleMessage('en', en);
  calls.length = 0;
  server.refuses = false;
  server.stuck = [];
  server.holders = {};

  server.detections = [
    detection('d1'),
    detection('d2', { outcome: 'None', wasDryRun: true }),
  ];

  server.blocks = [block('b1', 'bot_one'), block('b1', 'bot_two'), block('b2', 'bot_three')];
});

afterEach(() => {
  wrapper?.unmount();
  document.body.innerHTML = '';
});

describe('SpamCatchesView', () => {
  it('undoes one catch and says what came back and what did not', async () => {
    const page = await open();

    expect(page.get('[data-catch="d1"]').text()).toContain('punish the viewer');
    expect(page.get('[data-catch="d2"]').text()).toContain('The bot did nothing');

    await page.get('[data-catch="d1"] [data-catch-undo]').trigger('click');
    await flushPromises();

    expect(calls).toEqual(['overturn d1']);
    expect(page.get('[data-catch="d1"] [data-catch-outcome]').text()).toContain('The viewer can chat again');
    expect(page.get('[data-catch="d1"] [data-catch-outcome]').text()).toContain('cannot come back');
    expect(page.find('[data-catch="d1"] [data-catch-undo]').exists()).toBe(false);
    expect(page.find('[data-catch="d2"] [data-catch-undo]').exists()).toBe(true);
  });

  it('keeps a refused undo open and shows the reason of the platform', async () => {
    server.refuses = true;
    const page = await open();

    await page.get('[data-catch="d1"] [data-catch-undo]').trigger('click');
    await flushPromises();

    expect(page.get('[data-catch="d1"] [data-catch-refusal]').text()).toContain(reason);
    expect(page.get('[data-catch="d1"]').text()).not.toContain('The viewer can chat again');
    expect(page.find('[data-catch="d1"] [data-catch-undo]').exists()).toBe(true);
  });

  it('restores one group and counts the accounts the platform kept banned, with the reason', async () => {
    server.stuck = ['bot_two'];
    const page = await open('follow-bots');

    await page.get('[data-follow-bots="b1"] [data-follow-bots-restore]').trigger('click');
    await flushPromises();

    const result = page.get('[data-follow-bots="b1"] [data-follow-bots-result]').text();

    expect(calls).toEqual(['restore b1']);
    expect(result).toContain('1 account restored.');
    expect(result).toContain(`1 account is still blocked or banned: ${reason}`);
    expect(page.find('[data-follow-bots="b1"] [data-follow-bots-restore]').exists()).toBe(true);
    expect(page.get('[data-follow-bots="b2"]').text()).toContain('Blocked and banned.');
  });

  it.each([
    ['mass_ban', 'a mass ban still holds it'],
    ['network_nuke', 'a network nuke still holds it'],
  ])('says an undone viewer stays banned when %s holds the account', async (holder, words) => {
    server.holders = { d1: holder };
    const page = await open();

    await page.get('[data-catch="d1"] [data-catch-undo]').trigger('click');
    await flushPromises();

    const outcome = page.get('[data-catch="d1"] [data-catch-outcome]').text();

    expect(outcome).toContain(`The account stays banned: ${words}.`);
    expect(outcome).toContain('cannot come back');
    expect(outcome).not.toContain('can chat again');
  });

  it('counts a held account apart from the accounts that are free again', async () => {
    server.holders = { bot_two: 'mass_ban' };
    const page = await open('follow-bots');
    const group = '[data-follow-bots="b1"]';

    await page.get(`${group} [data-follow-bots-restore]`).trigger('click');
    await flushPromises();

    const result = page.get(`${group} [data-follow-bots-result]`);
    const summary = page.get(`${group} [data-slot="summary-row-body"]`).text();
    const held = '1 account stays banned: a mass ban or network nuke still holds it.';

    expect(result.text()).toContain('1 account restored.');
    expect(result.text()).toContain(held);
    expect(result.attributes('data-tone')).toBe('warning');
    expect(summary).toContain(`1 account restored. ${held}`);
    expect(summary).not.toContain('These accounts are restored.');

    await page.get(`${group} [data-follow-bots-trigger]`).trigger('click');
    await flushPromises();

    const lines = page.findAll(`${group} li`).map((line) => line.text());

    expect(lines[0]).not.toContain('stays banned');
    expect(lines[1]).toContain('The account stays banned: a mass ban still holds it.');
  });

  it('never calls a group restored when every account in it is still held', async () => {
    server.blocks = [
      {
        ...block('b2', 'bot_three'),
        restoredAt: undoneAt,
        heldBy: 'network_nuke',
      },
    ];

    const page = await open('follow-bots');
    const summary = page.get('[data-follow-bots="b2"] [data-slot="summary-row-body"]').text();

    expect(summary).toContain('1 account stays banned: a mass ban or network nuke still holds it.');
    expect(summary).not.toContain('These accounts are restored.');
  });
});
