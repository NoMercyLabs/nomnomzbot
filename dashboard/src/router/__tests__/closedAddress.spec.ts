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

import { channelAccessKey, type ResolvedAccess } from '@/api/access';
import type { ChannelSummary } from '@/api/channels';
import { queryClient } from '@/api/queryClient';
import { systemStatusQuery } from '@/api/system';
import { chosenChannelId } from '@/composables/useCurrentChannel';

import { channelVariants } from '../channelRoutes';
import { closedReason, viewerChatGuard } from '../closedAddress';
import { saasOnly } from '../saasOnly';

const http = vi.hoisted(() => ({
  GET: vi.fn<(path: string, init: unknown) => Promise<unknown>>(),
  use: (): undefined => undefined,
}));

vi.mock('@/api/client', () => ({ client: http }));

const page = defineComponent({ render: () => null });
const pages: RouteRecordRaw[] = [
  {
    path: '',
    name: 'dashboard-home',
    component: page,
  },
  {
    path: 'chat',
    name: 'dashboard-chat',
    component: page,
  },
  {
    path: 'viewer-chat',
    name: 'dashboard-viewer-chat',
    component: page,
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

  router.beforeEach(viewerChatGuard);

  return router;
}

function access(keys: string[]): ResolvedAccess {
  return {
    userId: 'u1',
    broadcasterId: 'c1',
    effectiveLevel: 'Moderator',
    communityStanding: 'Viewer',
    communityLevel: 'Viewer',
    managementRole: 'Moderator',
    managementLevel: 'Moderator',
    permitRole: null,
    permitCapabilities: [],
    winningSource: 'management',
    heldActionKeys: keys,
  };
}

beforeEach(() => {
  queryClient.clear();
  closedReason.value = null;
  chosenChannelId.value = 'c1';
  queryClient.setQueryData(['channels', 'moderated'], []);

  queryClient.setQueryData(['channels', 'mine'], [
    {
      id: 'c1',
      login: 'me',
      displayName: 'me',
      isLive: false,
      role: 'broadcaster',
      provider: 'twitch',
    } as const satisfies ChannelSummary,
  ]);
});

describe('the viewer chat address of a person who has the full chat', () => {
  it('opens the chat instead and says why', async () => {
    queryClient.setQueryData(channelAccessKey('c1'), access(['chat:read', 'chat:viewer:read']));
    const router = makeRouter();

    await router.push('/app/viewer-chat');

    expect(router.currentRoute.value.name).toBe('dashboard-chat');
    expect(closedReason.value).toBe('viewerChat');
  });

  it('keeps the channel prefix of the address it replaces', async () => {
    queryClient.setQueryData(channelAccessKey('c1'), access(['chat:read']));
    const router = makeRouter();

    await router.push('/app/u/me/viewer-chat');

    expect(router.currentRoute.value.fullPath).toBe('/app/u/me/chat');
  });

  it('stays open, and says nothing, for a person without the full chat', async () => {
    queryClient.setQueryData(channelAccessKey('c1'), access(['chat:viewer:read']));
    const router = makeRouter();

    await router.push('/app/viewer-chat');

    expect(router.currentRoute.value.name).toBe('dashboard-viewer-chat');
    expect(closedReason.value).toBeNull();
  });
});

describe('a billing address on an instance that is not hosted', () => {
  it('goes home and says why', async () => {
    queryClient.setQueryData(systemStatusQuery.queryKey, { isSaas: false });

    const target = await saasOnly();

    expect(target).toEqual({ name: 'dashboard-home' });
    expect(closedReason.value).toBe('hosted');
  });

  it('opens on a hosted instance and says nothing', async () => {
    queryClient.setQueryData(systemStatusQuery.queryKey, { isSaas: true });

    const target = await saasOnly();

    expect(target).toBe(true);
    expect(closedReason.value).toBeNull();
  });
});
