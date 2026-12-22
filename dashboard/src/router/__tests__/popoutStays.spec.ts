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

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent } from 'vue';
import { createMemoryHistory, createRouter, type Router } from 'vue-router';

import { popoutStays } from '../popoutStays';

const page = defineComponent({ render: () => null });
const open = vi.fn<typeof window.open>();

function makeRouter(): Router {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/popout/chat',
        name: 'popout-chat',
        component: page,
        meta: { popout: true },
      },
      {
        path: '/popout/other',
        name: 'popout-other',
        component: page,
        meta: { popout: true },
      },
      {
        path: '/app/settings',
        name: 'dashboard-settings',
        component: page,
      },
      {
        path: '/sign-in',
        name: 'sign-in',
        component: page,
      },
      {
        path: '/app/chat',
        name: 'dashboard-chat',
        component: page,
      },
    ],
  });

  router.beforeEach(popoutStays(router));

  return router;
}

// Stoney 2026-12-22: "if i go to display settings in the docked version then it should not kick me back to the
// main mobile bot dashboard. i am now stuck without chat in my obs."
describe('a popped-out page keeps its window', () => {
  beforeEach(() => {
    open.mockReset();
    vi.stubGlobal('open', open);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('opens a link to a dashboard page in a new window and stays on the dock page', async () => {
    const router = makeRouter();

    await router.push('/popout/chat');
    await router.push({ name: 'dashboard-settings' });

    expect(router.currentRoute.value.name).toBe('popout-chat');
    expect(open).toHaveBeenCalledTimes(1);
    expect(open.mock.calls[0]?.[0]).toBe('/app/settings');
    expect(open.mock.calls[0]?.[1]).toBe('_blank');
  });

  it('moves between popped-out pages in the same window', async () => {
    const router = makeRouter();

    await router.push('/popout/chat');
    await router.push({ name: 'popout-other' });

    expect(router.currentRoute.value.name).toBe('popout-other');
    expect(open).not.toHaveBeenCalled();
  });

  it('lets a later guard send the person to sign in inside the window', async () => {
    const router = makeRouter();

    await router.push('/popout/chat');

    router.beforeEach((to) =>
      to.name === 'popout-other'
        ? { name: 'sign-in' }
        : true);

    await router.push({ name: 'popout-other' });

    expect(router.currentRoute.value.name).toBe('sign-in');
    expect(open).not.toHaveBeenCalled();
  });

  it('leaves the dashboard itself alone', async () => {
    const router = makeRouter();

    await router.push('/app/chat');
    await router.push({ name: 'dashboard-settings' });

    expect(router.currentRoute.value.name).toBe('dashboard-settings');
    expect(open).not.toHaveBeenCalled();
  });
});
