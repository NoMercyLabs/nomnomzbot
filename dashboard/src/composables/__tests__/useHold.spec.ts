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
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent, nextTick, ref, useTemplateRef } from 'vue';

import { useHold } from '../useHold';

const HOLD_MS = 600;

async function mountRow() {
  const on = ref(true);
  const held = vi.fn<() => void>();
  const pressed = vi.fn<() => void>();

  const wrapper = mount(defineComponent({
    setup() {
      useHold(useTemplateRef<HTMLElement>('row'), () => on.value, held);

      return { pressed };
    },
    template: '<div ref="row"><button @click="pressed">name</button><a href="#x">link</a></div>',
  }), { attachTo: document.body });

  await nextTick();

  return {
    wrapper,
    on,
    held,
    pressed,
  };
}

async function down(element: Element, pointerType: string): Promise<void> {
  element.dispatchEvent(new PointerEvent('pointerdown', {
    bubbles: true,
    pointerType,
    button: 0,
  }));

  await vi.advanceTimersByTimeAsync(HOLD_MS);
}

describe('useHold', () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
    document.body.innerHTML = '';
  });

  it('opens once for a held finger, and the click that ends the hold presses nothing', async () => {
    const { wrapper, held, pressed } = await mountRow();
    const button = wrapper.get('button').element;

    await down(button, 'touch');
    button.dispatchEvent(new Event('contextmenu', { bubbles: true, cancelable: true }));
    button.click();

    expect(held).toHaveBeenCalledTimes(1);
    expect(pressed).not.toHaveBeenCalled();

    // The next press is a press again.
    button.click();

    expect(pressed).toHaveBeenCalledTimes(1);
  });

  it('keeps the browser menu away from a held finger', async () => {
    const { wrapper } = await mountRow();
    const button = wrapper.get('button').element;
    const menu = new Event('contextmenu', { bubbles: true, cancelable: true });

    await down(button, 'touch');
    button.dispatchEvent(menu);

    expect(menu.defaultPrevented).toBe(true);
  });

  it('leaves a mouse and a link alone', async () => {
    const { wrapper, held } = await mountRow();

    await down(wrapper.get('button').element, 'mouse');
    await down(wrapper.get('a').element, 'touch');

    expect(held).not.toHaveBeenCalled();
  });

  it('does nothing while it is off', async () => {
    const { wrapper, on, held } = await mountRow();

    on.value = false;
    await down(wrapper.get('button').element, 'touch');

    expect(held).not.toHaveBeenCalled();
  });
});
