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

import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { readdirSync, readFileSync } from 'node:fs';
import { join, relative, resolve } from 'node:path';
import { createPinia, setActivePinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent, h } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import { TooltipProvider } from '@/components/ui/tooltip';
import { i18n } from '@/i18n';

import CatalogControls from '../components/CatalogControls.vue';
import { CONTROL_STATES } from '../components/controls/families';
import en from '../i18n/en.json';

const src = resolve(__dirname, '../../../..');

let mounted: VueWrapper | null = null;

beforeEach(() => {
  // The slider measures its thumb, and jsdom has no observer for that.
  vi.stubGlobal('ResizeObserver', class {
    observe(): void {}
    unobserve(): void {}
    disconnect(): void {}
  });

  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  vi.unstubAllGlobals();
});

async function show(): Promise<VueWrapper> {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/', component: { template: '<div />' } }],
  });

  await router.push('/');

  // The frame mounts the one TooltipProvider; the tooltip on this tab needs it.
  const host = defineComponent(() => () => h(TooltipProvider, () =>
    h(CatalogControls)));

  mounted = mount(host, {
    attachTo: document.body,
    // The chart library needs a laid out page; the stub stands for the drawn chart.
    global: {
      plugins: [i18n, router],
      stubs: { ChartPanel: true },
    },
  });

  await flushPromises();

  return mounted;
}

function sourceFiles(folder: string): string[] {
  return readdirSync(folder, { withFileTypes: true }).flatMap((entry) => {
    const path = join(folder, entry.name);

    if (entry.isDirectory())
      return entry.name === '__tests__'
        ? []
        : sourceFiles(path);

    return /\.(vue|ts)$/.test(entry.name)
      ? [path]
      : [];
  });
}

// A family is used when a file outside its own folder and outside the catalog imports it.
function usedFamilies(): string[] {
  const used = new Set<string>();

  for (const file of sourceFiles(src)) {
    const path = relative(src, file).replaceAll('\\', '/');

    if (path.startsWith('views/dashboard/catalog/')) continue;

    for (const [, family] of readFileSync(file, 'utf8').matchAll(/@\/components\/ui\/([a-z-]+)/g)) {
      if (family !== undefined && !path.startsWith(`components/ui/${family}/`)) {
        used.add(family);
      }
    }
  }

  return [...used].sort();
}

describe('the catalog controls tab', () => {
  it('draws every kit family the dashboard uses, and no other', async () => {
    const wrapper = await show();
    const drawn = wrapper.findAll('[data-family]').map((row) => row.attributes('data-family'));

    expect(drawn.sort()).toEqual(usedFamilies());
  });

  it('gives every family, for each state, a drawn control or a reason', async () => {
    const wrapper = await show();
    const silent: string[] = [];

    for (const row of wrapper.findAll('[data-family]')) {
      for (const state of CONTROL_STATES) {
        const drawn = row.find(`[data-specimen="${state}"] > *`).exists();
        const reason = row.find(`[data-left-out~="${state}"]`).exists();

        if (drawn === reason) {
          silent.push(`${row.attributes('data-family')} ${state}`);
        }
      }
    }

    expect(silent).toEqual([]);
  });

  it('groups the families by job, the jobs and the families sorted by name', async () => {
    const wrapper = await show();
    const titles = wrapper.findAll('[data-slot="panel-card"] h2').map((title) => title.text());
    const jobs = Object.values(en.dashboard.catalog.controls.job);

    expect(titles.filter((title) => jobs.includes(title))).toEqual([...jobs].sort());

    for (const list of wrapper.findAll('[data-catalog="controls"] ul.divide-y')) {
      const names = list.findAll('[data-family]').map((row) => row.attributes('data-family'));

      expect(names).toEqual([...names].sort());
    }
  });

  it('holds the focus line on the focused control and leaves the focus of the page alone', async () => {
    const wrapper = await show();
    const marked = wrapper.get('[data-family="button"] [data-specimen="focus"] button');

    expect(marked.attributes('data-focus-shown')).toBe('true');
    expect(document.activeElement).toBe(document.body);
  });
});
