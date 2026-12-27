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

import { VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createMemoryHistory, createRouter } from 'vue-router';

import type { OperatorNotice } from '@/api/adminNotices';
import { queryClient } from '@/api/queryClient';
import { i18n } from '@/i18n';

import AdminChannelConsoleView from '../AdminChannelConsoleView.vue';
import en from '../i18n/en.json';

type Options = {
  params: { path: Record<string, string>; query?: { Page: number; Take: number } };
  body?: { text: string };
};

type Refusal = {
  status: number;
  code: string;
  message: string;
};

// The bot's side: the notices it holds, the next refusal, and a gate that keeps a send waiting.
let held: OperatorNotice[] = [];
let refusal: Refusal | null = null;
let gate: Promise<void> = Promise.resolve();
let keys: string[] = [];

vi.mock('@/composables/usePlatformCan', () => ({
  usePlatformCan: () => ({ known: { value: true }, can: (key: string) => keys.includes(key) }),
}));

vi.mock('@/api/client', () => {
  const ok = (data: object) => ({ data, response: { status: 200, ok: true } });

  const refused = ({ status, code, message }: Refusal) => ({
    error: { code, message },
    response: { status, ok: false },
  });

  return {
    client: {
      use: () => undefined,
      GET: async (path: string, { params }: Options) => {
        if (path.endsWith('/admin/tenants/{broadcasterId}'))
          return ok({ data: {
            id: 't1',
            name: 'sample_streamer',
            status: 'active',
            deploymentMode: 'saas',
          } });

        if (!path.endsWith('/notices') || params.path.broadcasterId !== 't1')
          return ok({ data: {} });

        const { Page, Take } = params.query!;

        return ok({ data: held.slice((Page - 1) * Take, Page * Take), total: held.length });
      },
      POST: async (_path: string, { body }: Options) => {
        await gate;

        if (refusal)
          return refused(refusal);

        const sent = {
          id: `n${held.length + 1}`,
          text: body!.text,
          sentBy: 'Support Sam',
          sentAt: '2026-12-26T10:00:00Z',
        } as const satisfies OperatorNotice;

        held = [sent, ...held];

        return ok({ data: sent });
      },
      DELETE: async (_path: string, { params }: Options) => {
        if (refusal)
          return refused(refusal);

        held = held.filter((notice) => notice.id !== params.path.noticeId);

        return ok({});
      },
    },
  };
});

let mounted: VueWrapper | null = null;

beforeEach(() => {
  held = [];
  refusal = null;
  gate = Promise.resolve();
  keys = ['tenant:notice', 'tenant:access', 'user:impersonate'];
  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  queryClient.clear();
});

async function settle(): Promise<void> {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
}

async function openNotices(): Promise<void> {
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

  await router.push('/app/admin/channels/t1/notices');

  mounted = mount(AdminChannelConsoleView, {
    attachTo: document.body,
    global: { plugins: [i18n, router, [VueQueryPlugin, { queryClient }]] },
  });

  await settle();
}

const find = <T extends HTMLElement>(selector: string) => document.body.querySelector<T>(selector);
const dialog = () => find('[role="dialog"]');
const field = () => find<HTMLTextAreaElement>('[data-send-notice-text]')!;
const sendButton = () => find<HTMLButtonElement>('[data-form-action]')!;
const rows = () =>
  [...document.body.querySelectorAll<HTMLElement>('[data-slot="summary-row-text"]')]
    .map((row) => row.textContent ?? '');

async function press(selector: string): Promise<void> {
  find(selector)!.click();
  await settle();
}

async function write(text: string): Promise<void> {
  await press('[data-send-notice]');
  field().value = text;
  field().dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
}

describe('sending a notice', () => {
  it('names the streamer, counts the characters, and lists the sent notice', async () => {
    await openNotices();
    await write('  Unban the bot.\nThen reload.  ');

    expect(dialog()!.textContent).toContain('Send a notice to sample_streamer');
    expect(dialog()!.textContent).toContain('31/500');

    await press('[data-form-action]');

    expect(held.map((notice) => notice.text)).toEqual(['Unban the bot.\nThen reload.']);
    expect(dialog()).toBeNull();
    // Each typed line is its own block on the page, so the row text holds no line break.
    expect(rows()[0]).toContain('Unban the bot.Then reload.');
    expect(rows()[0]).toContain('by Support Sam');
    expect(rows()[0]).toContain('Not closed yet');
  });

  it('sends nothing without text and says what is missing', async () => {
    await openNotices();
    await write('  \n ');
    await press('[data-form-action]');

    expect(held).toEqual([]);
    expect(dialog()!.textContent).toContain('Write the notice first.');
  });

  it('cannot be sent twice while the first send runs', async () => {
    let release: () => void = () => undefined;

    gate = new Promise<void>((done) => {
      release = done;
    });

    await openNotices();
    await write('Hello');
    await press('[data-form-action]');

    expect(sendButton().disabled).toBe(true);

    field().dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', ctrlKey: true }));
    release();
    await settle();

    expect(held).toHaveLength(1);
    expect(dialog()).toBeNull();
  });

  it('keeps the typed text and shows the reason when the send fails', async () => {
    refusal = {
      status: 400,
      code: 'VALIDATION_FAILED',
      message: 'A notice can have at most 500 characters.',
    };

    await openNotices();
    await write('Keep me');
    await press('[data-form-action]');

    expect(field().value).toBe('Keep me');
    expect(find('[data-form-error]')!.textContent).toContain('at most 500 characters');

    refusal = null;
    await press('[data-form-action]');

    expect(held.map((notice) => notice.text)).toEqual(['Keep me']);
  });
});

describe('the notices of a channel', () => {
  const waiting = {
    id: 'open',
    text: 'Newest',
    sentBy: '',
    sentAt: '2026-12-26T10:00:00Z',
  } as const satisfies OperatorNotice;

  const closed = {
    id: 'closed',
    text: 'Oldest',
    sentBy: 'Support Sam',
    sentAt: '2026-12-24T10:00:00Z',
    readAt: '2026-12-25T10:00:00Z',
  } as const satisfies OperatorNotice;

  it('says when a notice was closed, and offers take back only on an open one', async () => {
    held = [waiting, closed];
    await openNotices();

    expect(rows()[0]).toContain('Newest');
    expect(rows()[0]).toContain('Not closed yet');
    expect(rows()[0]).not.toContain(' by ');
    expect(rows()[1]).toContain('Closed in the dashboard Dec\u00A025,\u00A02026');
    expect(document.body.querySelectorAll('[data-take-back]')).toHaveLength(1);
  });

  it('takes an open notice back after a confirm', async () => {
    held = [waiting, closed];
    await openNotices();
    await press('[data-take-back]');

    expect(find('[data-confirm-subject]')!.textContent).toContain('Newest');
    expect(held).toHaveLength(2);

    await press('[data-confirm-action]');

    expect(held.map((notice) => notice.id)).toEqual(['closed']);
    expect(rows()).toHaveLength(1);
    expect(find('[role="alertdialog"]')).toBeNull();
  });

  it('shows the closed state when somebody closed the notice first', async () => {
    held = [waiting];
    await openNotices();
    await press('[data-take-back]');

    held = [{ ...waiting, readAt: '2026-12-26T11:00:00Z' }];

    refusal = {
      status: 409,
      code: 'NOTICE_ALREADY_READ',
      message: 'This notice was already read, so it cannot be taken back.',
    };

    await press('[data-confirm-action]');

    expect(find('[data-confirm-error]')!.textContent).toBe(
      'Somebody on the channel already closed this notice, so it cannot be taken back.',
    );

    expect(rows()[0]).toContain('Closed in the dashboard Dec\u00A026,\u00A02026');
    expect(find('[data-take-back]')).toBeNull();
  });

  it('goes back a page when the last notice of the last page is taken back', async () => {
    held = Array.from({ length: 26 }, (_, i) => ({
      ...waiting,
      id: `n${i}`,
      text: `Notice ${i}`,
    }));

    await openNotices();

    const next = [...document.body.querySelectorAll('button')]
      .find((button) => button.textContent?.trim() === en.dashboard.admin.pager.next)!;

    next.click();
    await settle();
    expect(rows()).toHaveLength(1);

    await press('[data-take-back]');
    await press('[data-confirm-action]');

    expect(rows()).toHaveLength(25);
  });

  it('shows the list but no way to send or take back without the key', async () => {
    keys = [];
    held = [waiting];
    await openNotices();

    expect(rows()[0]).toContain('Newest');
    expect(find('[data-send-notice]')).toBeNull();
    expect(find('[data-take-back]')).toBeNull();
  });
});
