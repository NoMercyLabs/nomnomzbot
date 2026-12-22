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

import { mount, type VueWrapper } from '@vue/test-utils';
import { describe, expect, it } from 'vitest';
import { defineComponent, h, nextTick, ref } from 'vue';

import { useWheelSideways } from '@/composables/useWheelSideways';

const STRIP_WIDTH = 200;
const CONTENT_WIDTH = 600;

const Strip = defineComponent({
  setup() {
    const strip = ref<HTMLElement>();

    useWheelSideways(strip);

    return () => h('div', { ref: strip });
  },
});

async function mountStrip(contentWidth: number): Promise<HTMLElement> {
  const wrapper: VueWrapper = mount(Strip, { attachTo: document.body });
  const strip = wrapper.element as HTMLElement;

  Object.defineProperty(strip, 'clientWidth', { configurable: true, value: STRIP_WIDTH });
  Object.defineProperty(strip, 'scrollWidth', { configurable: true, value: contentWidth });

  // jsdom has no layout and keeps scrollLeft at 0, so the strip remembers where it was moved to.
  Object.defineProperty(strip, 'scrollLeft', {
    configurable: true,
    writable: true,
    value: 0,
  });

  await nextTick();

  return strip;
}

function turn(strip: HTMLElement, delta: { deltaX: number; deltaY: number }): WheelEvent {
  const wheel = new WheelEvent('wheel', {
    ...delta,
    bubbles: true,
    cancelable: true,
  });

  strip.dispatchEvent(wheel);

  return wheel;
}

describe('useWheelSideways', () => {
  it('moves the strip sideways on a wheel turn and keeps the page still', async () => {
    const strip = await mountStrip(CONTENT_WIDTH);
    const wheel = turn(strip, { deltaX: 0, deltaY: 120 });

    expect(strip.scrollLeft).toBe(120);
    expect(wheel.defaultPrevented).toBe(true);
  });

  it('moves the strip back on a wheel turn the other way', async () => {
    const strip = await mountStrip(CONTENT_WIDTH);

    strip.scrollLeft = 300;
    turn(strip, { deltaX: 0, deltaY: -100 });

    expect(strip.scrollLeft).toBe(200);
  });

  it('leaves a sideways gesture to the browser', async () => {
    const strip = await mountStrip(CONTENT_WIDTH);
    const wheel = turn(strip, { deltaX: 90, deltaY: 10 });

    expect(strip.scrollLeft).toBe(0);
    expect(wheel.defaultPrevented).toBe(false);
  });

  it('lets the page scroll when the strip does not overflow', async () => {
    const strip = await mountStrip(STRIP_WIDTH);
    const wheel = turn(strip, { deltaX: 0, deltaY: 120 });

    expect(wheel.defaultPrevented).toBe(false);
  });

  it('lets the page scroll when the strip is at the end of the turn', async () => {
    const strip = await mountStrip(CONTENT_WIDTH);

    strip.scrollLeft = CONTENT_WIDTH - STRIP_WIDTH;
    const wheel = turn(strip, { deltaX: 0, deltaY: 120 });

    expect(wheel.defaultPrevented).toBe(false);
  });

  it('lets the page scroll up when the strip is at its start', async () => {
    const strip = await mountStrip(CONTENT_WIDTH);
    const wheel = turn(strip, { deltaX: 0, deltaY: -120 });

    expect(wheel.defaultPrevented).toBe(false);
  });
});
