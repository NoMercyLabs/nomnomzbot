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

import { mount } from '@vue/test-utils';
import { describe, expect, it } from 'vitest';
import { createMemoryHistory, createRouter } from 'vue-router';

import { i18n } from '@/i18n';

import words from '../i18n/en.json';
import ForbiddenView from '../ForbiddenView.vue';

async function open(query: string) {
  i18n.global.mergeLocaleMessage('en', words);

  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: { template: '<div />' } },
      { path: '/forbidden', component: ForbiddenView },
    ],
  });

  await router.push(`/forbidden${query}`);

  return mount(ForbiddenView, { global: { plugins: [i18n, router] } });
}

describe('the forbidden page', () => {
  it('says the page needs a permission, under one h1', async () => {
    const wrapper = await open('?from=%2Fapp%2Fcommands');

    expect(wrapper.findAll('h1')).toHaveLength(1);
    expect(wrapper.find('h1').text()).toBe(words.site.forbidden.title);
    expect(wrapper.text()).toContain(words.site.forbidden.body);
  });

  it('offers one Back to Dashboard button that goes to the first open page', async () => {
    const wrapper = await open('?back=%2Fapp%2Fstream');
    const links = wrapper.findAll('[data-slot="task-actions"] a');

    expect(links).toHaveLength(1);
    expect(links[0]!.attributes('href')).toBe('/app/stream');
    expect(links[0]!.text()).toBe(words.site.forbidden.back);
  });

  it('falls back to home when the back address leaves the app', async () => {
    const wrapper = await open('?back=%2F%2Fevil.example');

    expect(wrapper.find('[data-slot="task-actions"] a').attributes('href')).toBe('/');
  });
});
