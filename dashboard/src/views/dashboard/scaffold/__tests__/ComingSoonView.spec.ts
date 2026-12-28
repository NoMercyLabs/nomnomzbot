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

import { mount, RouterLinkStub } from '@vue/test-utils';
import { describe, expect, it, vi } from 'vitest';

import { i18n } from '@/i18n';

import ComingSoonView from '../ComingSoonView.vue';

const held = vi.hoisted(() => ({ label: 'games' }));

// Keep the real module: PageHeader injects routeLocationKey to pick its crumb.
vi.mock(import('vue-router'), async (importOriginal) => ({
  ...await importOriginal(),
  useRoute: (() => ({ meta: { comingSoon: held.label }, params: {} })) as never,
}));

function render() {
  return mount(ComingSoonView, {
    global: {
      plugins: [i18n],
      stubs: { RouterLink: RouterLinkStub },
    },
  });
}

describe('the coming-soon page', () => {
  it('says in one line what a planned page will do', () => {
    held.label = 'games';
    const text = render().text();

    expect(text).toContain('Coming soon');
    expect(text).toContain('Run chat games for your viewers');
  });

  it('falls back to the plain line for a page with no description', () => {
    held.label = 'home';
    const text = render().text();

    expect(text).toContain('is planned and not built yet');
  });

  it('offers a way back to the viewer page on an address with no sidebar', () => {
    held.label = 'viewer.games';

    expect(render().getComponent(RouterLinkStub).props('to')).toEqual({ name: 'viewer-me' });
  });

  it('centers the state in the page body under the header', () => {
    held.label = 'gallery';
    const body = render().get('[data-slot=page-body]');

    expect(body.classes()).toContain('items-center');
    expect(body.classes()).toContain('justify-center');
    expect(body.text()).toContain('widgets');
  });
});
