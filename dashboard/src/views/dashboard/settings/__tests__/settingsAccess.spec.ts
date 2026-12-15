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
import { queryClient } from '@/api/queryClient';
import { systemStatusQuery } from '@/api/system';
import { chosenChannelId } from '@/composables/useCurrentChannel';
import { accessGuard } from '@/router/accessGuard';

import { forbiddenRoute } from '@/views/site/forbidden/route';

import { dashboardSettingsRoutes } from '../route';

vi.mock('@/api/client', () => ({
  client: { GET: vi.fn<() => void>(), use: (): undefined => undefined },
}));

const page = defineComponent({ render: () => null });

// The real settings records, with the lazy page swapped for an empty one: only the gate is under test.
const gated = dashboardSettingsRoutes
  .filter((route) => typeof route.meta?.action === 'string')
  .map((route): RouteRecordRaw => ({ ...route, component: page }) as RouteRecordRaw);

const homeRoute = {
  path: '',
  name: 'dashboard-home',
  component: page,
  meta: { action: 'dashboard:read' },
} as const satisfies RouteRecordRaw;

function makeRouter(): Router {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/app',
        component: page,
        children: [homeRoute, ...gated],
      },
      {
        path: forbiddenRoute.path,
        name: forbiddenRoute.name,
        component: page,
      },
    ],
  });

  router.beforeEach(accessGuard(router));

  return router;
}

function hold(keys: string[]): void {
  const access: ResolvedAccess = {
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

  queryClient.setQueryData(channelAccessKey('c1'), access);
}

beforeEach(() => {
  queryClient.clear();
  chosenChannelId.value = 'c1';

  queryClient.setQueryData(
    ['channels', 'mine'],
    [
      {
        id: 'c1',
        login: 'me',
        displayName: 'me',
        isLive: false,
        role: 'broadcaster',
        provider: 'twitch',
      },
    ],
  );

  queryClient.setQueryData(['channels', 'moderated'], []);
  // The billing page opens on a hosted instance only; these tests run as one.
  queryClient.setQueryData(systemStatusQuery.queryKey, { isSaas: true });
});

describe('settings pages', () => {
  it('name an action key on every page that reads channel data', () => {
    expect(gated.length).toBeGreaterThanOrEqual(10);
  });

  // The bot basics and personality pages only read what the dashboard home reads, so they have no key of their own.
  // A refused page opens the forbidden page, which carries the asked address and leads back to the dashboard home.
  it.each(
    gated
      .filter((route) => route.meta?.action !== 'dashboard:read')
      .map((route) => [route.name, route.path, route.meta?.action] as const),
  )('%s sends a person without its key to the forbidden page', async (_name, path) => {
    hold(['dashboard:read']);
    const router = makeRouter();

    await router.push(`/app/${path}`);

    expect(router.currentRoute.value.name).toBe('forbidden');
    expect(router.currentRoute.value.query).toEqual({ from: `/app/${path}`, back: '/app' });
  });

  it.each(gated.map((route) => [route.name, route.path, route.meta?.action] as const))(
    '%s opens for a person who holds its key',
    async (name, path, action) => {
      hold(['dashboard:read', String(action)]);
      const router = makeRouter();

      await router.push(`/app/${path}`);

      expect(router.currentRoute.value.name).toBe(name);
    },
  );
});
