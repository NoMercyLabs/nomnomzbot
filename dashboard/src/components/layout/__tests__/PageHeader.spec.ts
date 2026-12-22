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
import { flushPromises, mount } from '@vue/test-utils';
import { describe, expect, it } from 'vitest';
import { createMemoryHistory, createRouter } from 'vue-router';

import PageHeader from '../PageHeader.vue';

describe('PageHeader actions group', () => {
  const wrapper = mount(PageHeader, {
    props: { title: 'Music' },
    slots: { actions: '<button>Go</button>' },
  });
  const group = wrapper.find('[data-slot="page-actions"]');
  const classes = group.classes();

  it('is only pushed to the right edge once the header is wide enough for one row', () => {
    expect(classes).toContain('@2xl:ml-auto');
    expect(classes).not.toContain('ml-auto');
  });

  it('keeps the title and the actions on one compact row below md, and drops the actions to the right of a second line only when they do not fit', () => {
    const row = wrapper.get('header > div').classes();

    expect(classes).toContain('max-md:ml-auto');
    expect(classes).toContain('max-md:w-auto');
    expect(row).toContain('max-md:min-h-12');
    expect(row).not.toContain('max-md:flex-nowrap');
  });

  // Stoney, 2026-12-22: a row of header buttons that never wrapped made Overlays 402 px wide on a 390 px phone.
  it('wraps the actions on a phone and keeps them inside the screen width', () => {
    expect(classes).toContain('flex-wrap');
    expect(classes).not.toContain('max-md:flex-nowrap');
    expect(classes).not.toContain('max-md:shrink-0');
    expect(classes).toContain('max-md:max-w-full');
  });

  it('keeps the wide layout: wrapping lines in a narrow pane, one right-aligned row from @2xl', () => {
    expect(classes).toContain('w-full');
    expect(classes).toContain('@2xl:w-auto');
    expect(classes).toContain('@2xl:ml-auto');
  });

  it('draws a compact tab band below md', () => {
    const bar = mount(PageHeader, { props: { title: 'Music' }, slots: { bar: '<i />' } }).get(
      '[data-slot="page-bar"]',
    );

    expect(bar.classes()).toContain('max-md:min-h-10');
    expect(bar.classes()).toContain('max-md:px-4');
  });
});

describe('PageHeader without page actions', () => {
  const wrapper = mount(PageHeader, { props: { title: 'Readability' } });
  const classes = wrapper.get('[data-slot="page-actions"]').classes();

  it('keeps the frame icons beside the title on a phone instead of a row of their own', () => {
    expect(classes).not.toContain('w-full');
    expect(classes).toContain('ml-auto');
    expect(classes).toContain('flex-nowrap');
  });
});

describe('PageHeader back link', () => {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: { template: '<div />' } },
      {
        path: '/list',
        name: 'list',
        component: { template: '<div />' },
      },
    ],
  });

  function open(props: Record<string, unknown>) {
    return mount(PageHeader, {
      props: {
        title: 'Pipeline',
        crumb: 'Pipelines',
        ...props,
      },
      slots: { actions: '<button>Go</button>' },
      global: { plugins: [router], mocks: { $t: (key: string): string => key } },
    });
  }

  it('renders before the crumb and the title, not in the actions', () => {
    const header = open({ back: { name: 'list' } });
    const back = header.get('[data-slot="back-link"]').element;
    const title = header.get('h1').element;
    const crumb = header.get('[data-slot="page-crumb"]').element;
    const actions = header.get('[data-slot="page-actions"]').element;

    expect(back.compareDocumentPosition(title) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(back.compareDocumentPosition(crumb) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(actions.contains(back)).toBe(false);
  });

  it('goes to the route location it is given', async () => {
    await router.push('/');
    const header = open({ back: { name: 'list' } });

    await header.get('[data-slot="back-link"]').trigger('click');
    await flushPromises();

    expect(router.currentRoute.value.name).toBe('list');
  });

  it('is absent when the page names no way back', () => {
    expect(open({}).find('[data-slot="back-link"]').exists()).toBe(false);
  });
});

// Stoney 2026-12-06: "i asked for 1 uniform ui". Each page typed its own crumb: Economy said "Community" while the
// sidebar puts it under Loyalty, and Quotes and Random Responses said nothing. A sidebar page shows its sidebar group.
describe('PageHeader crumb', () => {
  async function openOn(routeName: string, crumb?: string) {
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [{
        path: '/page',
        name: routeName,
        component: { template: '<div />' },
      }],
    });

    await router.push('/page');

    return mount(PageHeader, {
      props: { title: 'Page', crumb },
      global: { plugins: [router], mocks: { $t: (key: string): string => key } },
    });
  }

  const crumbOf = (header: Awaited<ReturnType<typeof openOn>>): string | undefined =>
    header.find('[data-slot="page-crumb"]').exists()
      ? header.get('[data-slot="page-crumb"]').text()
      : undefined;

  it('names the sidebar group of a sidebar page, even over a crumb the page passes', async () => {
    expect(crumbOf(await openOn('dashboard-quotes'))).toBe('Loyalty');
    expect(crumbOf(await openOn('dashboard-economy', 'Community'))).toBe('Loyalty');
    expect(crumbOf(await openOn('dashboard-pick-lists'))).toBe('Build');
  });

  it('names nothing for a page that is a sidebar group of its own', async () => {
    expect(crumbOf(await openOn('dashboard-people', 'Community'))).toBeUndefined();
  });

  it('keeps the crumb a page off the sidebar names', async () => {
    expect(crumbOf(await openOn('dashboard-pipeline-workbench', 'Pipelines'))).toBe('Pipelines');
  });
});

describe('PageHeader control bar', () => {
  const wrapper = mount(PageHeader, {
    props: { title: 'Commands' },
    slots: { bar: '<button>Sort</button><button>Tabs</button>' },
  });
  const classes = wrapper.get('[data-slot="page-bar"]').classes();

  it('wraps its controls onto a second row on a phone, so a tab is never cut at the edge', () => {
    expect(classes).toContain('flex-wrap');
  });

  it('grows with the wrapped row instead of holding a fixed height that clips it', () => {
    expect(classes).toContain('min-h-12');
    expect(classes).not.toContain('h-12');
  });
});
