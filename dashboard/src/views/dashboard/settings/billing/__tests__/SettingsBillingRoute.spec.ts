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

import { beforeEach, describe, expect, it } from 'vitest';
import { createMemoryHistory, createRouter, type Router } from 'vue-router';

import { queryClient } from '@/api/queryClient';
import { systemStatusQuery } from '@/api/system';

import { settingsBillingRoute } from '../route';

const page = { template: '<div />' };

function testRouter(): Router {
  return createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        ...settingsBillingRoute,
        path: '/app/settings/billing',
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

beforeEach(() => {
  queryClient.clear();
});

describe('the settings billing route', () => {
  it('opens on a hosted (saas) instance', async () => {
    queryClient.setQueryData(systemStatusQuery.queryKey, { isSaas: true });
    const router = testRouter();

    await router.push('/app/settings/billing');

    expect(router.currentRoute.value.name).toBe('dashboard-settings-billing');
  });

  it('sends the streamer home on a self-hosted instance, which has no plans', async () => {
    queryClient.setQueryData(systemStatusQuery.queryKey, { isSaas: false });
    const router = testRouter();

    await router.push('/app/settings/billing');

    expect(router.currentRoute.value.name).toBe('dashboard-home');
  });
});
