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

import { enableAutoUnmount, flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent } from 'vue';
import { createMemoryHistory, createRouter, RouterView, type Router } from 'vue-router';

import { i18n, setLocale } from '@/i18n';
import { siteOnlyRoutes } from '@/router/siteOnly';
import { followSiteTitle } from '@/router/siteTitle';
import dutchHome from '@/views/site/home/i18n/nl.json';

import { sitePages } from '../../../vite.site.config';

const Shell = defineComponent({ components: { RouterView }, template: '<RouterView />' });

const fetched = vi.fn<(input: unknown) => Promise<Response>>(async () => Response.json({}));

function siteOnlyRouter(): Router {
  return createRouter({ history: createMemoryHistory(), routes: siteOnlyRoutes });
}

// The first visit to a page imports the site frame and the page cold (3.6 s alone, far more beside a build).
// Every page the tests land on is opened once while the file loads, where no test timeout runs.
await Promise.all(['/', '/login', '/does-not-exist'].map((path) => siteOnlyRouter().push(path)));

async function visit(path: string): Promise<{ wrapper: VueWrapper; router: Router }> {
  const router = siteOnlyRouter();

  await router.push(path);
  const wrapper: VueWrapper = mount(Shell, { global: { plugins: [router, i18n] } });

  await flushPromises();

  return { wrapper, router };
}

// A page left mounted draws its late parts after the test window is gone: "window is not defined" in LiveWidget.
enableAutoUnmount(afterEach);

beforeEach(() => {
  fetched.mockClear();
  vi.stubGlobal('fetch', fetched);
  vi.stubEnv('VITE_SIGN_IN_OPEN', 'false');
});

afterEach(() => {
  vi.unstubAllEnvs();
  vi.unstubAllGlobals();
});

describe('the public site router', () => {
  it('has the home, features, login and not-found pages, and nothing else', () => {
    const router: Router = createRouter({ history: createMemoryHistory(), routes: siteOnlyRoutes });
    const names = router
      .getRoutes()
      .map((route) => String(route.name ?? ''))
      .filter(Boolean);

    expect(names.sort()).toEqual(['features', 'home', 'login', 'not-found']);
  });

  // The static host answers 404 for a path without its own file, so the build config lists every real page.
  it('lists each of its real pages in the site build config', () => {
    const pages: string[] = (siteOnlyRoutes[0]?.children ?? [])
      .map((child) => child.path)
      .filter((path) => path !== '');

    expect(pages).toEqual([...sitePages]);
  });

  it.each(['/app', '/app/u/someone/commands', '/setup'])(
    'sends %s back to the home page',
    async (path) => {
      const { router } = await visit(path);

      expect(router.currentRoute.value.fullPath).toBe('/');
      expect(router.currentRoute.value.name).toBe('home');
    },
  );

  it('shows the not-found page for an unknown path', async () => {
    const { wrapper, router } = await visit('/does-not-exist');

    expect(router.currentRoute.value.name).toBe('not-found');
    expect(wrapper.find('h1').text()).toBe('This page does not exist');
  });

  it('keeps the header sign-in on a disabled Coming soon, sends the main actions to self-hosting and makes no request', async () => {
    const { wrapper } = await visit('/');
    const signIn = wrapper.findAll('button').filter((button) => button.text() === 'Coming soon');
    const selfHost = wrapper.findAll('a').filter((link) => link.text() === 'Self-host it free');

    expect(signIn.length).toBeGreaterThanOrEqual(1);
    expect(signIn.every((button) => button.attributes('disabled') !== undefined)).toBe(true);
    expect(selfHost.length).toBeGreaterThanOrEqual(2);
    expect(selfHost.every((link) => link.attributes('href') === 'https://docs.nomnomz.bot')).toBe(true);
    expect(fetched).not.toHaveBeenCalled();
  });

  it('sets the page title from the home words once they load, and again for the chosen language', async () => {
    const router: Router = createRouter({ history: createMemoryHistory(), routes: siteOnlyRoutes });

    document.title = 'from the HTML';
    followSiteTitle(router);
    await router.push('/');
    mount(Shell, { global: { plugins: [router, i18n] } });
    await flushPromises();

    expect(document.title).toBe('NomNomzBot: streaming made easy, even the hard parts');

    await setLocale('nl');
    await flushPromises();

    expect(document.title).toBe(dutchHome.site.home.title);
    await setLocale('en');
  });

  it('shows Coming soon on the login page and makes no request', async () => {
    const { wrapper, router } = await visit('/login');

    expect(router.currentRoute.value.name).toBe('login');
    expect(wrapper.find('button[disabled]').text()).toBe('Coming soon');
    expect(fetched).not.toHaveBeenCalled();
  });
});
