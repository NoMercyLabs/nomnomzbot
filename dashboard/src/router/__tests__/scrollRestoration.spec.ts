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

import { flushPromises } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, type App } from 'vue';
import { createRouter, createWebHistory, RouterView, type Router } from 'vue-router';

import { installScrollRestoration, useWindowScroll } from '../scrollRestoration';

const page = { template: '<div />' };
const Root = defineComponent({
  components: { RouterView },
  setup() {
    useWindowScroll();
  },
  template: '<RouterView />',
});

const scrolled = vi.fn<(options: ScrollToOptions) => void>();
let app: App | null = null;

async function start(): Promise<Router> {
  const router = createRouter({
    history: createWebHistory(),
    routes: [
      { path: '/', component: page },
      { path: '/features', component: page },
    ],
  });

  app = createApp(Root);
  installScrollRestoration(app, router);
  app.use(router);
  await router.push('/');

  const host = document.createElement('div');

  document.body.append(host);
  app.mount(host);
  await flushPromises();
  scrolled.mockClear();

  return router;
}

// The place the router keeps for a path, as its own capture writes it.
function keep(path: string, top: number): void {
  sessionStorage.setItem(`vue:scroll:${path}`, JSON.stringify({ default: { left: 0, top } }));
}

async function goBack(router: Router): Promise<void> {
  const arrived = new Promise<void>((resolve) => {
    const stop = router.afterEach(() => {
      stop();
      resolve();
    });
  });

  router.back();
  await arrived;
  await flushPromises();
}

beforeEach(() => {
  sessionStorage.clear();
  history.replaceState(null, '', '/');
  vi.stubGlobal('scrollTo', scrolled);
});

afterEach(() => {
  app?.unmount();
  app = null;
  document.body.innerHTML = '';
  vi.unstubAllGlobals();
});

describe('where the window stands after a navigation', () => {
  // Stoney, 2026-12-22: "I'm at the end of the page instead of the top of the page. Very bad."
  it('opens a linked page at its top, also when the reader left that page at its end before', async () => {
    const router = await start();

    keep('/features', 8100);
    await router.push('/features');
    await flushPromises();

    expect(scrolled.mock.calls).toEqual([[{ left: 0, top: 0 }]]);
  });

  it('returns to the kept place on back', async () => {
    const router = await start();

    await router.push('/features');
    await flushPromises();
    keep('/', 9900);
    scrolled.mockClear();
    await goBack(router);

    expect(scrolled.mock.calls).toEqual([[{ left: 0, top: 9900 }]]);
  });

  it('goes to the top again on the next link after a back', async () => {
    const router = await start();

    await router.push('/features');
    await goBack(router);
    keep('/features', 4500);
    scrolled.mockClear();
    await router.push('/features');
    await flushPromises();

    expect(scrolled.mock.calls).toEqual([[{ left: 0, top: 0 }]]);
  });
});
