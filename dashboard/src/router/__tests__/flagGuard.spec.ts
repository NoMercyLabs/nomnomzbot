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

import { beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent } from 'vue';
import { createMemoryHistory, createRouter, type RouteRecordRaw, type Router } from 'vue-router';

import type { ChannelSummary } from '@/api/channels';
import { clientFlagsKey, type ClientFlag } from '@/api/clientFlags';
import { queryClient } from '@/api/queryClient';
import { chosenChannelId } from '@/composables/useCurrentChannel';

import { channelVariants } from '../channelRoutes';
import { flagGuard } from '../flagGuard';

const http = vi.hoisted(() => ({
  GET: vi.fn<(path: string, init: unknown) => Promise<unknown>>(),
  use: (): undefined => undefined,
}));

vi.mock('@/api/client', () => ({ client: http }));

const page = defineComponent({ render: () => null });
const pages: RouteRecordRaw[] = [
  {
    path: 'overlays',
    name: 'dashboard-overlays',
    component: page,
  },
  {
    path: 'overlays/visual-editor',
    name: 'dashboard-visual-editor',
    component: page,
    meta: { flag: 'visual-editor' },
  },
];

function makeRouter(): Router {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/app',
        component: page,
        children: pages,
      },
      {
        path: '/app/u/:channelName',
        component: page,
        children: channelVariants(pages),
      },
    ],
  });

  router.beforeEach(flagGuard);

  return router;
}

function channel(id: string, login: string): ChannelSummary {
  return {
    id,
    login,
    displayName: login,
    isLive: false,
    role: 'broadcaster',
    provider: 'twitch',
  };
}

function seedFlags(channelId: string, flags: ClientFlag[]): void {
  queryClient.setQueryData(clientFlagsKey(channelId), flags);
}

beforeEach(() => {
  queryClient.clear();
  http.GET.mockReset();
  chosenChannelId.value = 'c1';

  queryClient.setQueryData(['channels', 'mine'], [channel('c1', 'me'), channel('c2', 'friend')]);
  queryClient.setQueryData(['channels', 'moderated'], []);
});

describe('the client flag guard', () => {
  it('sends a visit to a flagged page one level up while the flag is off', async () => {
    seedFlags('c1', [{ key: 'visual-editor', enabled: false }]);
    const router = makeRouter();

    await router.push('/app/overlays/visual-editor');

    expect(router.currentRoute.value.name).toBe('dashboard-overlays');
  });

  it('opens the flagged page while the flag is on in the channel', async () => {
    seedFlags('c1', [{ key: 'visual-editor', enabled: true }]);
    const router = makeRouter();

    await router.push('/app/overlays/visual-editor');

    expect(router.currentRoute.value.name).toBe('dashboard-visual-editor');
  });

  it('reads the flag of the channel the address names, and keeps the channel prefix on the way up', async () => {
    seedFlags('c1', [{ key: 'visual-editor', enabled: true }]);
    seedFlags('c2', [{ key: 'visual-editor', enabled: false }]);
    const router = makeRouter();

    await router.push('/app/u/friend/overlays/visual-editor');

    expect(router.currentRoute.value.path).toBe('/app/u/friend/overlays');
  });

  it('keeps the page closed when the bot does not answer the flag read', async () => {
    http.GET.mockResolvedValue({
      data: undefined,
      error: { title: 'down' },
      response: { status: 500 },
    });

    const router = makeRouter();

    await router.push('/app/overlays/visual-editor');

    expect(http.GET).toHaveBeenCalledWith(
      '/api/v{version}/channels/{channelId}/client-flags',
      { params: { path: { version: '1', channelId: 'c1' } } },
    );

    expect(router.currentRoute.value.name).toBe('dashboard-overlays');
  });

  it('leaves a page without a flag alone', async () => {
    const router = makeRouter();

    await router.push('/app/overlays');

    expect(router.currentRoute.value.name).toBe('dashboard-overlays');
    expect(http.GET).not.toHaveBeenCalled();
  });
});
