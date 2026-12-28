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
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';

import type { FederationServer, FederationServerKey } from '@/api/federationPeers';
import { i18n } from '@/i18n';

import { accessPath } from '../../__tests__/heldKeys';
import FederationView from '../FederationView.vue';
import en from '../i18n/en.json';

type Body = Record<string, string | boolean>;
type Call = {
  method: string;
  path: string;
  body?: Body;
  params?: Body;
};
type Answer = {
  data?: object;
  error?: object;
  response: { status: number; ok: boolean };
};

const serversPath = '/api/v{version}/federation/peers';
const startPath = '/api/v{version}/federation/handshake/start';
const pollPath = '/api/v{version}/federation/handshake/poll';
const joinPath = '/api/v{version}/federation/handshake/join';
const trustPath = '/api/v{version}/federation/peers/{peerId}/trust';
const revokePath = '/api/v{version}/federation/peers/{peerId}/revoke';
const acceptPath = '/api/v{version}/federation/peers/{peerId}/keys/{keyId}/accept';

const calls: Call[] = [];
let servers: FederationServer[] = [];
let platformKeys: string[] = [];
let pollAnswer: Answer;
let joinAnswer: Promise<Answer>;

const ok = (data: object): Answer => ({ data: { data }, response: { status: 200, ok: true } });

const refusal = (status: number, code: string): Answer => ({
  error: { code },
  response: { status, ok: false },
});

function key(id: string, extra: Partial<FederationServerKey> = {}): FederationServerKey {
  return {
    id,
    peerId: 'p1',
    keyId: `key-${id}`,
    algorithm: 'rsa-sha256',
    publicKey: 'public key',
    validFrom: '2026-12-01T10:00:00Z',
    validTo: null,
    isActive: true,
    fingerprint: 'AAAA BBBB CCCC DDDD EEEE FFFF 0000 1111',
    ...extra,
  };
}

function server(extra: Partial<FederationServer> = {}): FederationServer {
  return {
    id: 'p1',
    instanceId: 'other-instance',
    displayName: 'Other bot',
    baseUrl: 'https://other.example.com',
    deploymentMode: 'self_host_full',
    trustState: 'trusted',
    firstSeenAt: '2026-12-01T10:00:00Z',
    lastHandshakeAt: '2026-12-02T10:00:00Z',
    activeKeys: [key('k1')],
    awaitingKeys: [],
    lastSendFailure: null,
    ...extra,
  };
}

function listed(): Answer {
  return {
    data: { data: servers, hasMore: false },
    response: { status: 200, ok: true },
  };
}

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string): Promise<Answer> => {
      calls.push({ method: 'GET', path });

      if (path === serversPath)
        return listed();

      return path === accessPath
        ? ok({ heldActionKeys: ['federation:optin:read'] })
        : ok([]);
    },
    POST: async (path: string, options: { body?: Body; params?: Body }): Promise<Answer> => {
      calls.push({
        method: 'POST',
        path,
        body: options.body,
        params: options.params,
      });

      if (path === startPath)
        return ok({
          userCode: 'WXYZ-1234',
          handshakeCode: 'handshake-1',
          fingerprint: '1111 2222 3333 4444 5555 6666 7777 8888',
        });

      if (path === pollPath)
        return pollAnswer;

      if (path === joinPath)
        return joinAnswer;

      if (path === revokePath) {
        servers = [server({ trustState: 'revoked', activeKeys: [] })];
      }

      return ok({});
    },
  },
}));

vi.mock('@/api/auth', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/api/auth')>()),
  useCurrentUser: () => ({
    data: ref({ isAdmin: true, platformPermissions: platformKeys }),
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

const writeText = vi.fn<(text: string) => Promise<void>>(async () => undefined);
let mounted: VueWrapper | null = null;

beforeEach(() => {
  calls.length = 0;
  servers = [server()];
  platformKeys = ['audit:read', 'iam:manage'];
  pollAnswer = ok({ status: 'pending', peer: null });
  joinAnswer = Promise.resolve(ok({ peer: server(), fingerprint: 'AAAA' }));
  writeText.mockClear();
  vi.stubGlobal('navigator', { clipboard: { writeText } });

  vi.stubGlobal('fetch', async () =>
    new Response(
      JSON.stringify({ fingerprint: '9999 8888 7777 6666 5555 4444 3333 2222' }),
    ));

  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  vi.unstubAllGlobals();
});

async function settle(): Promise<void> {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
}

async function open(): Promise<void> {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  mounted = mount(FederationView, {
    attachTo: document.body,
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await settle();
}

const find = (selector: string): HTMLElement | null => document.body.querySelector(selector);
const textOf = (selector: string): string => find(selector)?.textContent ?? '';
const posts = (path: string): Call[] => calls.filter((call) => call.path === path);

async function click(selector: string): Promise<void> {
  find(selector)!.click();
  await settle();
}

describe('Connected servers', () => {
  it('shows the code of a new connection and copies it', async () => {
    await open();
    await click('[data-server-connect]');

    expect(textOf('[data-connect-code]')).toBe('WXYZ-1234');

    await click('[data-connect-dialog] [data-copy-link]');

    expect(writeText.mock.calls).toEqual([['WXYZ-1234']]);
  });

  it('closes the code and asks for trust when the other server joined', async () => {
    pollAnswer = ok({
      status: 'complete',
      peer: { peer: server({ trustState: 'pending' }), fingerprint: 'AAAA' },
    });

    await open();
    await click('[data-server-connect]');

    expect(find('[data-connect-dialog]')).toBeNull();
    expect(textOf('[role="alertdialog"]')).toContain('Do you trust Other bot?');
  });

  it('says the code is over when the bot does not know it any more', async () => {
    pollAnswer = refusal(404, 'NOT_FOUND');

    await open();
    await click('[data-server-connect]');

    expect(textOf('[data-connect-over]')).toContain('too old or already used');
  });

  it('sends one join for two presses and says one text for a refused code', async () => {
    let answer: (value: Answer) => void = () => undefined;

    joinAnswer = new Promise((resolve) => {
      answer = resolve;
    });

    await open();
    await click('[data-server-join]');

    const input = find('#federation-join-code') as HTMLInputElement;

    input.value = ' ABCD-5678 ';
    input.dispatchEvent(new Event('input'));

    const form = input.closest('form')!;

    form.requestSubmit();
    await settle();
    form.requestSubmit();
    await settle();

    expect(posts(joinPath).map((call) => call.body)).toEqual([{ userCode: 'ABCD-5678' }]);

    answer(refusal(400, 'HANDSHAKE_CODE_INVALID'));
    await settle();

    expect(textOf('[data-join-dialog]')).toContain('This code is wrong, too old or already used.');
  });

  it('accepts a new key only after the answer to the question', async () => {
    servers = [server({ awaitingKeys: [key('k2', { isActive: false })] })];

    await open();
    await click('[data-key-accept]');

    expect(posts(acceptPath)).toEqual([]);

    await click('[data-confirm-action]');

    expect(posts(acceptPath).map((call) => call.params)).toEqual([
      {
        path: {
          version: '1',
          peerId: 'p1',
          keyId: 'key-k2',
        },
      },
    ]);
  });

  it('stops trusting only after the answer, and then says the server is not trusted', async () => {
    await open();

    expect(textOf('[data-server="p1"]')).toContain('Trusted');

    await click('[data-server-revoke]');

    expect(textOf('[role="alertdialog"]')).toContain('in both directions');
    expect(textOf('[role="alertdialog"]')).toContain('stays there');
    expect(posts(revokePath)).toEqual([]);

    await click('[data-confirm-action]');

    expect(posts(revokePath)).toEqual([
      {
        method: 'POST',
        path: revokePath,
        body: { reason: 'Stopped on the dashboard', blocked: false },
        params: { path: { version: '1', peerId: 'p1' } },
      },
    ]);

    expect(textOf('[data-server="p1"]')).toContain('No longer trusted');
    expect(find('[data-server-revoke]')).toBeNull();
    expect(find('[role="alertdialog"]')).toBeNull();
  });

  it('trusts a server again when it came back after trust was stopped', async () => {
    servers = [server({ trustState: 'revoked' })];

    await open();
    await click('[data-server-trust]');
    await click('[data-confirm-action]');

    expect(posts(trustPath)).toHaveLength(1);
  });

  it('shows a person who may only read the servers no way to change them', async () => {
    platformKeys = ['audit:read'];

    servers = [
      server({ awaitingKeys: [key('k2', { isActive: false })] }),
      server({ id: 'p2', trustState: 'pending' }),
    ];

    await open();

    expect(find('[data-server="p2"]')).not.toBeNull();
    expect(find('[data-server-connect]')).toBeNull();
    expect(find('[data-server-join]')).toBeNull();
    expect(find('[data-server-trust]')).toBeNull();
    expect(find('[data-server-revoke]')).toBeNull();
    expect(find('[data-key-accept]')).toBeNull();
    expect(posts(trustPath)).toEqual([]);
  });

  it('shows no card and asks for no servers without the platform read key', async () => {
    platformKeys = [];

    await open();

    expect(find('[data-view="federation-servers"]')).toBeNull();
    expect(posts(serversPath)).toEqual([]);
  });
});
