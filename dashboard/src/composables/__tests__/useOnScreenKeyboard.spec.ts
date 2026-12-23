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

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { effectScope, nextTick } from 'vue';

import { useOnScreenKeyboard } from '@/composables/useOnScreenKeyboard';

let scope = effectScope();

function screenIs(touch: boolean): void {
  vi.stubGlobal('matchMedia', (query: string) => ({
    matches: touch && query === '(pointer: coarse)',
    media: query,
    addEventListener: () => {},
    removeEventListener: () => {},
  }));
}

function pageIs(width: number, height: number): void {
  vi.stubGlobal('innerWidth', width);
  vi.stubGlobal('innerHeight', height);
  window.dispatchEvent(new Event('resize'));
}

function watched() {
  const keyboard = scope.run(() =>
    useOnScreenKeyboard());

  return () =>
    keyboard?.open.value;
}

function typingIn(tag: 'textarea' | 'button'): void {
  const element = document.createElement(tag);

  document.body.append(element);
  element.focus();
}

beforeEach(() => {
  scope = effectScope();
  screenIs(true);
  pageIs(390, 800);
});

afterEach(() => {
  scope.stop();
  document.body.replaceChildren();
  vi.unstubAllGlobals();
});

describe('the on-screen keyboard', () => {
  it('is open once the page gets shorter while a field has the focus', async () => {
    const open = watched();

    typingIn('textarea');
    pageIs(390, 480);
    await nextTick();

    expect(open()).toBe(true);
  });

  it('is closed again when the page has its height back', async () => {
    const open = watched();

    typingIn('textarea');
    pageIs(390, 480);
    pageIs(390, 800);
    await nextTick();

    expect(open()).toBe(false);
  });

  it('is never open with a mouse and keyboard', async () => {
    screenIs(false);
    const open = watched();

    typingIn('textarea');
    pageIs(390, 480);
    await nextTick();

    expect(open()).toBe(false);
  });

  it('is not open when a short page has no field in focus', async () => {
    const open = watched();

    typingIn('button');
    pageIs(390, 480);
    await nextTick();

    expect(open()).toBe(false);
  });

  it('does not take a rotation for a keyboard', async () => {
    const open = watched();

    typingIn('textarea');
    pageIs(844, 390);
    await nextTick();

    expect(open()).toBe(false);
  });

  it('sees the keyboard of a browser that leaves the page its height', async () => {
    const viewport = Object.assign(new EventTarget(), { height: 800, scale: 1 });

    vi.stubGlobal('visualViewport', viewport);
    const open = watched();

    typingIn('textarea');
    viewport.height = 460;
    viewport.dispatchEvent(new Event('resize'));
    await nextTick();

    expect(open()).toBe(true);
  });

  it('does not take a pinch zoom for a keyboard', async () => {
    const viewport = Object.assign(new EventTarget(), { height: 800, scale: 1 });

    vi.stubGlobal('visualViewport', viewport);
    const open = watched();

    typingIn('textarea');
    viewport.height = 400;
    viewport.scale = 2;
    viewport.dispatchEvent(new Event('resize'));
    await nextTick();

    expect(open()).toBe(false);
  });
});
