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

// A homepage widget never pops in or changes size: its picture and its live run are one frame, cut alike (Stoney,
// 2026-12-14: "assets still pop in and pop to size").
import { resolve } from 'node:path';

import { mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { nextTick } from 'vue';
import sharp from 'sharp';

import LiveWidget from '../LiveWidget.vue';
import { posterOf, savedArea } from '../widgetArea';
import widgetAreas from '../widgetAreas.json';

// Everything is in view at once.
class InView {
  constructor(private readonly report: IntersectionObserverCallback) {}
  observe(target: Element): void {
    this.report(
      [{ isIntersecting: true, target } as IntersectionObserverEntry],
      this as never,
    );
  }

  unobserve(): void {}
  disconnect(): void {}
}

let wrapper: VueWrapper;

async function show(): Promise<void> {
  wrapper = mount(LiveWidget, { props: { name: 'socials' }, attachTo: document.body });
  await nextTick();
  await nextTick();
}

async function report(settled: boolean): Promise<void> {
  const frame = wrapper.get('iframe').element as HTMLIFrameElement;

  window.dispatchEvent(new MessageEvent('message', {
    source: frame.contentWindow,
    data: { __nnzDemoArea: savedArea('socials'), settled },
  }));

  await nextTick();
}

beforeEach(() => {
  vi.stubGlobal('IntersectionObserver', InView);
});

afterEach(() => {
  wrapper?.unmount();
  vi.unstubAllGlobals();
});

describe('a live homepage widget', () => {
  it('stays hidden until its picture is loaded, so it never shows as an empty box', async () => {
    await show();
    expect(wrapper.classes()).not.toContain('brand-appear');
    expect(wrapper.attributes('style')).toContain('opacity: 0');

    await wrapper.get('img').trigger('load');
    expect(wrapper.classes()).toContain('brand-appear');
    expect(wrapper.attributes('style') ?? '').not.toContain('opacity: 0');
  });

  it('keeps its picture until the live widget has settled into the same look', async () => {
    await show();
    expect(wrapper.get('img').attributes('src')).toBe(posterOf('socials'));

    await report(false);
    expect(wrapper.find('img').exists()).toBe(true);
    expect(wrapper.get('iframe').classes()).toContain('opacity-0');

    await report(true);
    expect(wrapper.find('img').exists()).toBe(false);
    expect(wrapper.get('iframe').classes()).not.toContain('opacity-0');
  });

  it('shows the live widget when its picture cannot load', async () => {
    await show();
    await report(true);
    expect(wrapper.classes()).toContain('brand-appear');
  });
});

describe('the pictures of the live widgets', () => {
  it.each(Object.entries(widgetAreas))('%s is cut to the area the live widget draws in', async (key, area) => {
    const [name = '', scene] = key.split('|');
    const address = posterOf(name, scene || undefined);
    const picture = sharp(resolve('public', `.${address}`));
    const { width = 0, height = 0 } = await picture.metadata();

    expect([width, height]).toEqual([area.width * 2, area.height * 2]);
  });
});
