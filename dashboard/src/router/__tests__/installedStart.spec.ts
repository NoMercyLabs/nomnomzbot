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

import { afterEach, describe, expect, it, vi } from 'vitest';
import { defineComponent } from 'vue';
import { createMemoryHistory, createRouter, type Router } from 'vue-router';

import { installedStartGuard } from '@/router/guard';
import { homeRoute } from '@/views/site/home/route';

let signedIn = true;

vi.mock('@/api/auth', () => ({
  restoreSession: () => Promise.resolve(signedIn),
  takeOAuthLanding: () => false,
}));

const page = defineComponent({ render: () => null });

async function start(installed: boolean): Promise<Router> {
  vi.stubGlobal('matchMedia', () => ({ matches: installed }));
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/',
        name: homeRoute.name,
        component: page,
      },
      { path: '/app', component: page },
    ],
  });

  router.beforeEach(installedStartGuard);
  await router.push('/');

  return router;
}

afterEach(() => {
  signedIn = true;
  vi.unstubAllGlobals();
});

describe('the start of the installed app', () => {
  it('opens the dashboard for a signed-in person', async () => {
    expect((await start(true)).currentRoute.value.path).toBe('/app');
  });

  it('opens the home page for a signed-out person', async () => {
    signedIn = false;

    expect((await start(true)).currentRoute.value.path).toBe('/');
  });

  it('leaves a browser tab on the home page', async () => {
    expect((await start(false)).currentRoute.value.path).toBe('/');
  });

  it('still lets a signed-in person open the home page later', async () => {
    const router = await start(true);

    await router.push('/');

    expect(router.currentRoute.value.path).toBe('/');
  });
});
