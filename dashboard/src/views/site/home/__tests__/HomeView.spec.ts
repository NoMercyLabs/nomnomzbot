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
import { createMemoryHistory, createRouter, type Router } from 'vue-router';
import { defineComponent } from 'vue';
import { RouterView } from 'vue-router';

import { i18n } from '@/i18n';
import { isSignInOpen } from '@/lib/flags';
import { siteRoutes } from '@/router/site';

import words from '../i18n/en.json';
import {
  previewAreas,
  type PreviewArea,
} from '../preview/previewAreas';

// The feature story tells every area but the connections page (Stoney, 2026-12-22: OBS is told in the first folds).
const shownAreas = previewAreas.filter((area) => area !== 'platforms');

const Shell = defineComponent({ components: { RouterView }, template: '<RouterView />' });

function siteRouter(): Router {
  return createRouter({ history: createMemoryHistory(), routes: [siteRoutes] });
}

// The first visit to the root imports the site frame and the home page cold (3 s alone, far more beside a
// build). It happens while the file loads, where no test timeout runs, so the first test measures the page.
await siteRouter().push('/');

async function openRoot(): Promise<{ wrapper: VueWrapper; router: Router }> {
  const router = siteRouter();

  await router.push('/');
  const wrapper: VueWrapper = mount(Shell, { global: { plugins: [router, i18n] } });

  await flushPromises();

  return { wrapper, router };
}

afterEach(() => {
  document.body.innerHTML = '';
});

// A page left mounted keeps its timers and would patch nodes the cleanup above already removed.
// Registered last, so it runs first: the page unmounts before the body is emptied.
enableAutoUnmount(afterEach);

describe('the site root', () => {
  it('shows the home page instead of redirecting to sign in', async () => {
    const { wrapper, router } = await openRoot();

    expect(router.currentRoute.value.name).toBe('home');
    expect(wrapper.find('h1').text()).toBe('Streaming made easy. Even the hard parts.');
  });

  it('never sends a visitor to the app while sign-in is closed', async () => {
    const { wrapper } = await openRoot();

    expect(wrapper.findAll('a').some((link) => link.attributes('href') === '/app')).toBe(false);
  });

  // Stoney, 2026-12-22: the links to the self-host and integrations sections "doesn't matter anymore".
  it('points the header at the features page, and at no section of the home page', async () => {
    const { wrapper, router } = await openRoot();

    const targets = wrapper
      .findAll('header nav a')
      .map((link) => link.attributes('href') ?? '')
      .filter((href) => href.startsWith('/'));

    expect(targets).toEqual(['/features']);
    expect(router.resolve('/features').name).toBe('features');
  });

  // Stoney 2026-10-13, on a phone (translated from Dutch): "it is not really user-friendly on mobile, is it."
  it('puts the links, the language and connect behind one menu button on a small screen', async () => {
    const { wrapper } = await openRoot();

    await wrapper.find('button[aria-label="Open menu"]').trigger('click');
    await flushPromises();

    const panel: HTMLElement | null = document.querySelector('[role="dialog"]');

    expect(panel).not.toBeNull();
    const links: string[] = [...panel!.querySelectorAll('a')].map((link) =>
      link.textContent!.trim(),
    );

    expect(links).toEqual([
      'Features',
      'Documentation',
      'GitHub',
    ]);

    const docs: HTMLAnchorElement | undefined = [...panel!.querySelectorAll('a')].find(
      (link) => link.textContent!.trim() === 'Documentation',
    );

    expect(docs?.getAttribute('href')).toBe(words.site.home.docsUrl);
    expect(docs?.getAttribute('href')).toBe('https://docs.nomnomz.bot');

    expect(panel!.querySelector('[data-slot="select-trigger"]')).not.toBeNull();
    expect(panel!.querySelector('button[disabled]')!.textContent).toBe('Coming soon');
  });

  it('keeps the license restriction next to the hosting choice', async () => {
    const { wrapper } = await openRoot();

    expect(wrapper.text()).toContain(
      'You may not earn money with NomNomzBot: no selling it, and no paid hosting or paid service built on it. That right is reserved to NoMercy Labs.',
    );

    // Stoney, 2026-12-09: people may sell the overlay widgets, assets and designs they make.
    expect(wrapper.text()).toContain('Overlay widgets, assets and designs you make are yours to sell.');

    expect(wrapper.text()).toContain(
      'Running it for yourself, your friends and your community is free, forever',
    );
  });

  it('shows every area as its real dashboard page, one photograph each, named by its caption', async () => {
    const { wrapper } = await openRoot();
    const images = wrapper.findAll('img[data-testid="showcase-image"]');
    const pageOf = (area: PreviewArea) => `/showcase/${area}-page.webp`;
    const fileOf = (src: string | undefined) => src?.split('?')[0];

    expect(images.map((image) => fileOf(image.attributes('src'))).sort()).toEqual(shownAreas.map(pageOf).sort());

    // Each address carries the pictures' version, so a new capture is never shown from an old cache.
    for (const image of images) {
      expect(image.attributes('src')).toMatch(/\?v=.+$/);
    }

    for (const image of images) {
      const area = previewAreas.find((name) => fileOf(image.attributes('src')) === pageOf(name))!;

      expect(image.attributes('alt')).toBe(words.site.home.areas[area].caption);
      // Below the fold, so each loads as it nears the screen.
      expect(image.attributes('loading')).toBe('lazy');
    }
  });
});

describe('the network', () => {
  it('makes no request at all while the page opens, so nothing needs a session', async () => {
    const fetched = vi.fn<(input: unknown) => Promise<Response>>(async () => Response.json({}));

    vi.stubGlobal('fetch', fetched);
    await openRoot();
    vi.unstubAllGlobals();

    expect(fetched).not.toHaveBeenCalled();
  });
});

describe('the feature groups', () => {
  it('tell every area once, each with its headline, three things it does and no button of its own', async () => {
    const { wrapper } = await openRoot();
    const groups = wrapper.findAll('[data-feature-group]');
    const areas = groups.map((group) => group.attributes('data-feature-group'));

    // Each area once, in whatever order the sections are built.
    expect([...areas].sort()).toEqual([...shownAreas].sort());

    for (const group of groups) {
      const area = group.attributes('data-feature-group') as PreviewArea;
      const copy = words.site.home.areas[area];

      expect(group.text()).toContain(copy.headline);
      // A viewer called one sentence per section "very uninformative": each area lists what it does, as items.
      // A group can hold another (the editor holds the widgets), so only the items of this group count.
      const points = group
        .findAll('[data-slot="point"]')
        .filter((item) => item.element.closest('[data-feature-group]') === group.element)
        .map((item) => item.text());

      expect(points).toEqual(copy.points);
      expect(copy.points).toHaveLength(3);
      // The page has one loud action, the sign-in; a section never adds its own. A demo to play with is no action.
      expect(group.findAll('a, button:not([data-demo])')).toHaveLength(0);
    }
  });

  it('open with the three things that set the bot apart, right under the hero subtitle', async () => {
    const { wrapper } = await openRoot();
    const hero = wrapper.find('[data-slot="hero"]');
    const points = hero.findAll('[data-slot="point"]').map((item) => item.text());

    expect(points).toEqual(words.site.home.hero.points);
    expect(points).toHaveLength(3);
    // The fine print no longer repeats them.
    expect(words.site.home.hero.finePrint).not.toMatch(/credit card|seat/i);
  });

  // Stoney, 2026-12-22: "the unlimited free version is the self-hosted version. The SaaS version is not fully free."
  it('promise every feature for free only to a self-hoster, and a free base tier on the hosted version', async () => {
    const { wrapper } = await openRoot();
    const hero = wrapper.find('[data-slot="hero"]');
    const freeClaims = hero
      .findAll('[data-slot="point"]')
      .map((item) => item.text())
      .filter((point) => /free/i.test(point));

    expect(freeClaims).toEqual([
      'Self-host it and every feature is free. The hosted version gets a free base tier.',
    ]);

    expect(wrapper.find('#deploy').text()).toContain(
      'A free base tier with the core features; paid tiers add the rest',
    );

    expect(wrapper.text()).not.toContain('Free, forever.');
  });

  it('say once, above the groups, that the channel and the viewers are invented', async () => {
    const { wrapper } = await openRoot();

    expect(wrapper.text()).toContain(words.site.home.features.sampleNote);
    expect(wrapper.text()).toContain('crumb_tv');
  });
});

// Stoney, 2026-12-22: "you click add it to my OBS, and everything is handled for the user".
describe('the one-click demo', () => {
  const onStream = (wrapper: VueWrapper) =>
    wrapper.findAll('[data-stage-widget]').map((widget) => widget.attributes('data-stage-widget'));
  const sources = (wrapper: VueWrapper) =>
    wrapper.findAll('[data-stage-source]').map((source) => source.text());

  it('puts an overlay on the stream and lists its OBS source when its shelf card is clicked', async () => {
    const { wrapper } = await openRoot();
    const card = wrapper.find('[data-shelf-item="chat_box"]');

    expect(card.text()).toContain(words.site.home.oneClick.add);

    await card.trigger('click');

    expect(onStream(wrapper)).toEqual(['chat_box']);
    expect(sources(wrapper)).toEqual([words.site.home.stage.widgetSources.chat_box]);
    expect(card.attributes('aria-pressed')).toBe('true');
    expect(card.text()).toContain(words.site.home.oneClick.remove);
  });

  it('takes the overlay and its source away again on a second click, and says the stream is empty', async () => {
    const { wrapper } = await openRoot();
    const card = wrapper.find('[data-shelf-item="chat_box"]');

    await card.trigger('click');
    await card.trigger('click');

    expect(onStream(wrapper)).toEqual([]);
    expect(sources(wrapper)).toEqual([]);
    expect(card.attributes('aria-pressed')).toBe('false');
    expect(wrapper.find('[data-stage-demo]').text()).toContain(words.site.home.oneClick.empty);
  });

  // Stoney, 2026-12-22: "making advanced stuff just as easy as getting started".
  it('shows the road from a picked overlay to a tuned and a dragged one to code, in that order', async () => {
    const { wrapper } = await openRoot();
    const steps = wrapper.findAll('[data-ladder-step]');
    const copy = words.site.home.ladder.steps;

    expect(steps.map((step) => step.attributes('data-ladder-step'))).toEqual(['pick', 'tune', 'drag', 'code']);

    // The card's own lines only: the code step holds a span per colored word.
    expect(steps.map((step) => step.find(':scope > span:nth-of-type(2)').text())).toEqual([
      copy.pick.title,
      copy.tune.title,
      copy.drag.title,
      copy.code.title,
    ]);

    expect(wrapper.find('[data-skill-ladder]').text()).toContain(words.site.home.ladder.promise);
  });

  it('stacks a newer source on top and selects it, as OBS does', async () => {
    const { wrapper } = await openRoot();

    await wrapper.find('[data-shelf-item="goal_bar"]').trigger('click');
    await wrapper.find('[data-shelf-item="alerts"]').trigger('click');

    expect(sources(wrapper)).toEqual([
      words.site.home.stage.widgetSources.alerts,
      words.site.home.stage.widgetSources.goal_bar,
    ]);

    expect(wrapper.find('[data-stage-source="alerts"]').classes()).toContain('picked');
    expect(wrapper.find('[data-stage-source="goal_bar"]').classes()).not.toContain('picked');
  });
});

describe.each([false, true])('with sign-in open = %s', (open) => {
  beforeEach(() => {
    vi.stubEnv('VITE_SIGN_IN_OPEN', String(open));
  });

  afterEach(() => {
    vi.unstubAllEnvs();
  });

  it('renders the same page: the hero and the previews', async () => {
    const { wrapper } = await openRoot();

    expect(isSignInOpen()).toBe(open);
    expect(wrapper.find('h1').text()).toBe(words.site.home.hero.title);
    expect(wrapper.findAll('[data-feature-group]')).toHaveLength(shownAreas.length);
  });

  it('shows a link to the sign-in page when sign-in is open and a disabled button when it is closed', async () => {
    const { wrapper } = await openRoot();

    const links = wrapper
      .findAll('a')
      .filter((link) => link.text() === words.site.home.signIn && link.attributes('href') === '/login');
    const closed = wrapper
      .findAll('button[disabled]')
      .filter((button) => button.text() === words.site.home.comingSoon);

    expect(links.length > 0).toBe(open);
    expect(closed.length > 0).toBe(!open);
  });

  // aaoa, 2026-12-10: the main action was a disabled button. While sign-in is closed, the hero and the closing call
  // offer self-hosting instead, so the visitor always has a path that works.
  it('offers self-hosting as the main action while sign-in is closed', async () => {
    const { wrapper } = await openRoot();

    const selfHost = wrapper
      .findAll('a')
      .filter((link) => link.text() === words.site.home.selfHost);

    expect(selfHost.length).toBe(open
      ? 0
      : 2);

    selfHost.forEach((link) => expect(link.attributes('href')).toBe(words.site.home.docsUrl));
  });
});
