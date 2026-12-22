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
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { i18n } from '@/i18n';

import { featureCatalog, type CatalogFeature, type CatalogGroup } from '../components/featureCatalog';
import FeatureStage from '../components/FeatureStage.vue';
import { readyNote } from '../preview/featureFrame';

// Stoney, 2026-12-22: "why did things get all static?" The stage runs the real page live, over its picture.
function groupOf(key: string): CatalogGroup {
  const group = featureCatalog.find((part) => part.key === key);

  if (!group)
    throw new Error(`no part ${key}`);

  return group;
}

function featureOf(group: CatalogGroup, key: string): CatalogFeature {
  const feature = group.features.find((entry) => entry.key === key);

  if (!feature)
    throw new Error(`no feature ${key}`);

  return feature;
}

// The part is on the screen at once, on a wide window, with motion allowed.
class SeenAtOnce {
  private readonly seen: IntersectionObserverCallback;

  constructor(seen: IntersectionObserverCallback) {
    this.seen = seen;
  }

  observe(target: Element): void {
    this.seen([{ isIntersecting: true, target } as IntersectionObserverEntry], this as never);
  }

  unobserve(): void {}

  disconnect(): void {}
}

function wideWindow(query: string): MediaQueryList {
  return {
    matches: query.includes('min-width'),
    media: query,
    addEventListener: () => undefined,
    removeEventListener: () => undefined,
  } as never;
}

function stageOf(group: CatalogGroup, picked: CatalogFeature): VueWrapper {
  return mount(FeatureStage, {
    props: { group, picked },
    global: { plugins: [i18n], stubs: { LiveWidget: true } },
    attachTo: document.body,
  });
}

function sayReady(wrapper: VueWrapper): void {
  const frame = wrapper.find('[data-feature-page]').element as HTMLIFrameElement;

  window.dispatchEvent(new MessageEvent('message', { data: readyNote, source: frame.contentWindow }));
}

beforeEach(() => {
  vi.stubGlobal('IntersectionObserver', SeenAtOnce);
  vi.stubGlobal('matchMedia', wideWindow);
});

afterEach(() => {
  vi.unstubAllGlobals();
  document.body.innerHTML = '';
});

describe('the stage of a features part', () => {
  it('runs the page of the picked feature live, and shows it once the page has drawn', async () => {
    const chat = groupOf('chat');
    const wrapper = stageOf(chat, featureOf(chat, 'quotes'));

    await flushPromises();
    const frame = wrapper.find('[data-feature-page]');

    expect(frame.attributes('src')).toBe('/feature-preview.html?feature=quotes');
    expect(frame.classes()).not.toContain('is-on');
    expect(wrapper.find('[data-feature-picture="quotes"]').classes()).toContain('is-on');

    sayReady(wrapper);
    await flushPromises();

    expect(frame.classes()).toContain('is-on');
  });

  it('moves the same frame to the next picked feature, without loading it again', async () => {
    vi.useFakeTimers();
    const chat = groupOf('chat');
    const wrapper = stageOf(chat, featureOf(chat, 'quotes'));

    await flushPromises();
    sayReady(wrapper);
    await flushPromises();
    const frame = wrapper.find('[data-feature-page]');
    const asked = vi.spyOn((frame.element as HTMLIFrameElement).contentWindow as Window, 'postMessage');

    await wrapper.setProps({ picked: featureOf(chat, 'polls') });

    expect(asked).toHaveBeenCalledWith({ nnzFeature: 'polls' }, location.origin);
    expect(frame.attributes('src')).toBe('/feature-preview.html?feature=quotes');
    // The picture of the new feature covers the frame until its page has moved.
    expect(frame.classes()).not.toContain('is-on');

    vi.advanceTimersByTime(1000);
    await flushPromises();

    expect(frame.classes()).toContain('is-on');
    vi.useRealTimers();
  });

  // Stoney, 2026-12-22: "images are not preloaded and pop in instead of nicely animating".
  it('fetches every picture of the part when the part comes near, before any pick', async () => {
    const chat = groupOf('chat');
    const wrapper = stageOf(chat, featureOf(chat, 'quotes'));

    await flushPromises();
    const fetched = wrapper.findAll('[data-feature-picture]').map((picture) => picture.attributes('data-feature-picture'));

    expect(fetched).toContain('polls');
    expect(fetched.length).toBeGreaterThan(2);
  });

  it('keeps the old picture until the picked one has loaded, then fades to it', async () => {
    const chat = groupOf('chat');
    const wrapper = stageOf(chat, featureOf(chat, 'quotes'));

    await flushPromises();
    await wrapper.setProps({ picked: featureOf(chat, 'polls') });
    const quotes = wrapper.find('[data-feature-picture="quotes"]');
    const polls = wrapper.find('[data-feature-picture="polls"]');

    expect(quotes.classes()).toContain('is-on');
    expect(polls.classes()).not.toContain('is-on');

    await polls.trigger('load');
    await flushPromises();

    expect(polls.classes()).toContain('is-on');
    expect(quotes.classes()).not.toContain('is-on');
  });

  it('fades at once to a picture that has loaded before the pick', async () => {
    const chat = groupOf('chat');
    const wrapper = stageOf(chat, featureOf(chat, 'quotes'));

    await flushPromises();
    await wrapper.find('[data-feature-picture="polls"]').trigger('load');
    await flushPromises();
    await wrapper.setProps({ picked: featureOf(chat, 'polls') });

    expect(wrapper.find('[data-feature-picture="polls"]').classes()).toContain('is-on');
    expect(wrapper.find('[data-feature-picture="quotes"]').classes()).not.toContain('is-on');
  });

  // Stoney, 2026-12-22: "remove the zoomed in dashboard images". A picture has the scale of the live page.
  it('draws the picture of a short page at the scale of the live page, never zoomed to fill', async () => {
    const mods = groupOf('mods');
    const wrapper = stageOf(mods, featureOf(mods, 'reports'));

    await flushPromises();
    const picture = wrapper.find('[data-feature-picture="reports"]');

    expect(picture.attributes('style')).toContain('width: 100%');
    expect(picture.classes()).not.toContain('object-cover');
    expect(picture.classes()).not.toContain('size-full');
    expect(picture.attributes('data-picture-place')).toBe('page');
  });

  it('draws the picture of a dialog at its own size, in the middle', async () => {
    const build = groupOf('build');
    const wrapper = stageOf(build, featureOf(build, 'gallery'));

    await flushPromises();
    const picture = wrapper.find('[data-feature-picture="gallery"]');

    expect(picture.attributes('style')).toContain('width: 48.78%');
    expect(picture.attributes('data-picture-place')).toBe('dialog');
  });

  // Stoney, 2026-12-22: "You did not validate mobile". A desktop page shrunk to a phone's width cannot be read.
  describe('on a phone', () => {
    beforeEach(() => {
      vi.stubGlobal('matchMedia', (query: string) => ({ ...wideWindow(query), matches: false }));
    });

    it('runs the page live in a frame of a phone, where the dashboard draws its phone layout', async () => {
      const chat = groupOf('chat');
      const wrapper = stageOf(chat, featureOf(chat, 'quotes'));

      await flushPromises();
      const frame = wrapper.find('[data-feature-page]');

      expect(frame.attributes('src')).toBe('/feature-preview.html?feature=quotes');
      expect(frame.attributes('style')).toContain('width: 390px');
      expect(frame.attributes('style')).toContain('height: 700px');
      expect(wrapper.find('[data-feature-stage] .frame').attributes('style')).toContain('aspect-ratio: 390 / 700');
    });

    it('shows the picture taken of the phone layout, at the full width of the frame', async () => {
      const chat = groupOf('chat');
      const wrapper = stageOf(chat, featureOf(chat, 'quotes'));

      await flushPromises();
      const picture = wrapper.find('[data-feature-picture="quotes"]');

      expect(picture.attributes('src')).toContain('/showcase/features/quotes.phone.webp');
      expect(picture.attributes('style')).toContain('width: 100%');
      expect(picture.attributes('data-picture-place')).toBe('page');
    });

    it('keeps the wide picture of a dialog, in the middle of the frame', async () => {
      const build = groupOf('build');
      const wrapper = stageOf(build, featureOf(build, 'gallery'));

      await flushPromises();
      const picture = wrapper.find('[data-feature-picture="gallery"]');

      expect(picture.attributes('src')).toContain('/showcase/features/gallery.webp');
      expect(picture.attributes('style')).toContain('width: 100%');
      expect(picture.attributes('data-picture-place')).toBe('dialog');
    });
  });

  it('keeps the still picture for a feature that lives in a dialog', async () => {
    const build = groupOf('build');
    const wrapper = stageOf(build, featureOf(build, 'gallery'));

    await flushPromises();

    expect(wrapper.find('[data-feature-page]').exists()).toBe(false);
    expect(wrapper.find('[data-feature-picture="gallery"]').classes()).toContain('is-on');
  });
});
