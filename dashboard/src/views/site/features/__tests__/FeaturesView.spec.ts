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

import { existsSync } from 'node:fs';
import { resolve } from 'node:path';

import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, describe, expect, it } from 'vitest';
import { defineComponent } from 'vue';
import { createMemoryHistory, createRouter, RouterView, type Router } from 'vue-router';

import { i18n } from '@/i18n';
import { keysOf } from '@/lib/array';
import { siteRoutes } from '@/router/site';
import { siteOnlyRoutes } from '@/router/siteOnly';

import { featureCatalog } from '../components/featureCatalog';
import pictures from '../components/featurePictures.json';
import english from '../i18n/en.json';
import dutch from '../i18n/nl.json';

const Shell = defineComponent({ components: { RouterView }, template: '<RouterView />' });

function siteRouter(): Router {
  return createRouter({ history: createMemoryHistory(), routes: [siteRoutes] });
}

// The first visit imports the page cold; it happens while the file loads, where no test timeout runs.
await siteRouter().push('/features');

async function openFeatures(): Promise<VueWrapper> {
  const router = siteRouter();

  await router.push('/features');
  const wrapper: VueWrapper = mount(Shell, {
    global: { plugins: [router, i18n] },
    attachTo: document.body,
  });

  await flushPromises();

  return wrapper;
}

function shownFeatures(wrapper: VueWrapper): string[] {
  return wrapper.findAll('[data-feature]').map((feature) => feature.attributes('data-feature') ?? '');
}

const everyFeature = featureCatalog.flatMap((group) =>
  group.features.map((feature) => feature.key));

afterEach(() => {
  document.body.innerHTML = '';
});

describe('the features page', () => {
  it('lists every feature of the catalog, part by part, in the catalog order', async () => {
    const wrapper = await openFeatures();

    expect(wrapper.findAll('[data-feature-part]').map((part) => part.attributes('data-feature-part')))
      .toEqual(featureCatalog.map((group) => group.key));

    expect(shownFeatures(wrapper)).toEqual(everyFeature);
    expect(wrapper.find('[data-feature-count]').text()).toBe(`${everyFeature.length} features`);
  });

  it('keeps only what works out of the box when a new streamer asks for the basics', async () => {
    const wrapper = await openFeatures();

    await wrapper.findAll('[data-segmented] button').find((option) => option.text() === 'Just the basics')!
      .trigger('click');

    await flushPromises();

    const basics = featureCatalog.flatMap((group) =>
      group.features.filter((feature) => feature.level === 'ready').map((feature) => feature.key));

    expect(basics.length).toBeLessThan(everyFeature.length);
    expect(shownFeatures(wrapper)).toEqual(basics);
    expect(wrapper.findAll('[data-level="more"]')).toHaveLength(0);
  });

  it('narrows the page and its jump links to the features a search matches', async () => {
    const wrapper = await openFeatures();

    await wrapper.find('input[type="search"]').setValue('  SPAM ');
    await flushPromises();

    expect(shownFeatures(wrapper)).toEqual(['spam']);

    expect(wrapper.findAll('[data-feature-part]').map((part) => part.attributes('data-feature-part')))
      .toEqual(['safe']);

    expect(wrapper.findAll('main nav a').map((link) => link.attributes('href'))).toEqual(['#part-safe']);
    expect(wrapper.find('[data-feature-count]').text()).toBe('1 feature');
  });

  it('says so when nothing matches, and one button brings the whole list back', async () => {
    const wrapper = await openFeatures();

    await wrapper.find('input[type="search"]').setValue('zzzz');
    await flushPromises();

    expect(shownFeatures(wrapper)).toEqual([]);
    expect(wrapper.find('[data-feature-none]').text()).toContain('Nothing matches “zzzz”.');

    await wrapper.find('[data-feature-none] button').trigger('click');
    await flushPromises();

    expect(shownFeatures(wrapper)).toEqual(everyFeature);
    expect(wrapper.find('[data-feature-none]').exists()).toBe(false);
  });

  // Stoney, 2026-12-22: only the self-hosted bot has every feature for free.
  it('promises every feature for free only to a self-hoster', async () => {
    const wrapper = await openFeatures();

    expect(wrapper.find('[data-free-note]').text()).toBe(
      'Self-host it and every feature on this page is free. ' +
      'The hosted version gets a free base tier; paid tiers add the rest.',
    );
  });

  it('points every jump link at a part that is on the page', async () => {
    const wrapper = await openFeatures();

    const targets: string[] = wrapper.findAll('main nav a').map((link) => link.attributes('href') ?? '');

    expect(targets).toHaveLength(featureCatalog.length);
    expect(targets.filter((target) => !wrapper.find(target).exists())).toEqual([]);
  });
});

// Stoney, 2026-12-22: "It should actually show the full feature at work."
describe('the feature at work', () => {
  const pictured: readonly string[] = keysOf(pictures);

  it('has a picture of the real dashboard page for every feature of the catalog', () => {
    expect(everyFeature.filter((feature) => !pictured.includes(feature))).toEqual([]);
  });

  it('has the picture file of every listed feature, and lists no feature the catalog dropped', () => {
    const folder = resolve(process.cwd(), 'public', 'showcase', 'features');

    expect(pictured.filter((feature) => !existsSync(`${folder}/${feature}.webp`))).toEqual([]);
    expect(pictured.filter((feature) => !everyFeature.includes(feature))).toEqual([]);
  });

  it('shows the page of the pressed feature, and only that one', async () => {
    const wrapper = await openFeatures();
    const part = wrapper.find('[data-feature-part="chat"]');

    const on = (): string[] =>
      part.findAll('[data-feature-picture].is-on').map((picture) => picture.attributes('data-feature-picture') ?? '');

    expect(on()).toEqual(['builtins']);

    await part.find('[data-feature="commands"]').trigger('click');
    // The stage fades to a picture once it has loaded.
    await part.find('[data-feature-picture="commands"]').trigger('load');

    expect(on()).toEqual(['commands']);

    expect(part.find('[data-feature-picture="commands"]').attributes('src'))
      .toMatch(/\/showcase\/features\/commands\.(?:phone\.)?webp/);
  });
});

describe('the features words', () => {
  it('has a name and a text for every catalog feature, in English and in Dutch', () => {
    type Part = { features: Record<string, { name?: string; text?: string } | undefined> };

    const missing = Object.entries({ en: english, nl: dutch }).flatMap(([language, words]) =>
      featureCatalog.flatMap((group) => {
        const part = (words.site.features.groups as Record<string, Part | undefined>)[group.key];

        return group.features
          .filter((feature) => {
            const entry = part?.features[feature.key];

            return !entry?.name || !entry.text;
          })
          .map((feature) => `${language}:${group.key}.${feature.key}`);
      }));

    expect(missing).toEqual([]);
  });
});

describe('the public site build', () => {
  it('carries the features page too', () => {
    const paths: string[] = (siteOnlyRoutes[0]?.children ?? []).map((route) => route.path);

    expect(paths).toContain('features');
  });
});
