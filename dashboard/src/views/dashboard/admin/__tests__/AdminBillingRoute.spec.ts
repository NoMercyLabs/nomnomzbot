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
import { createMemoryHistory, createRouter, type Router } from 'vue-router';

import { queryClient } from '@/api/queryClient';
import { systemStatusQuery } from '@/api/system';

import { dashboardAdminBillingRoute } from '../route';

vi.mock('@/composables/usePlatformCan', async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  usePlatformCan: () => ({ known: { value: true }, can: () => true }),
}));

const page = { template: '<div />' };

function testRouter(): Router {
  return createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        ...dashboardAdminBillingRoute,
        path: '/app/admin/billing',
        component: page,
      },
      {
        path: '/',
        name: 'dashboard-home',
        component: page,
      },
    ],
  });
}

function setInstance(isSaas: boolean): void {
  queryClient.setQueryData(systemStatusQuery.queryKey, { isSaas });
}

beforeEach(() => {
  queryClient.clear();

  queryClient.setQueryData(['auth', 'me'], {
    id: 'u1',
    isAdmin: true,
    platformPermissions: ['billing:read'],
  });
});

describe('the admin billing route', () => {
  it('opens for an admin on a hosted (saas) instance', async () => {
    setInstance(true);

    const router = testRouter();

    await router.push('/app/admin/billing');

    expect(router.currentRoute.value.name).toBe('dashboard-admin-billing');
  });

  it('sends the admin home on a self-hosted instance, so a direct visit shows no billing page', async () => {
    setInstance(false);
    const router = testRouter();

    await router.push('/app/admin/billing');

    expect(router.currentRoute.value.name).toBe('dashboard-home');
  });
});
