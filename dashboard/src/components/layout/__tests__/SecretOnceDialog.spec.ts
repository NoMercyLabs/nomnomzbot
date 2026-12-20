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
import { afterEach, describe, expect, it, vi } from 'vitest';

import SecretOnceDialog from '@/components/layout/SecretOnceDialog.vue';
import { i18n } from '@/i18n';

const SECRET = 'nnz_live_SECRET_VALUE_123';
let mounted: VueWrapper | undefined;

const q = (selector: string): HTMLElement | null =>
  document.body.querySelector<HTMLElement>(selector);

function open(): VueWrapper {
  mounted = mount(SecretOnceDialog, {
    attachTo: document.body,
    props: {
      secret: SECRET,
      title: 'Your key',
      description: 'Shown once.',
      warning: 'Only time you see it.',
      copyLabel: 'Copy key',
      doneLabel: 'Done',
    },
    global: { plugins: [i18n] },
  });

  return mounted;
}

afterEach(() => {
  mounted?.unmount();
  document.body.innerHTML = '';
  vi.restoreAllMocks();
});

describe('SecretOnceDialog', () => {
  it('shows the secret once and ends only through Done', async () => {
    const wrapper = open();

    await flushPromises();

    expect(q('[data-secret]')?.textContent).toContain(SECRET);

    q('[data-secret-done]')?.click();
    await flushPromises();

    expect(wrapper.emitted('done')).toHaveLength(1);
  });

  it('a click outside the dialog and the Escape key do not end it', async () => {
    const wrapper = open();

    await flushPromises();
    document.body.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true }));
    document.body.dispatchEvent(new MouseEvent('click', { bubbles: true }));
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await flushPromises();

    expect(wrapper.emitted('done')).toBeUndefined();
    expect(q('[data-secret]')).not.toBeNull();
  });

  it('with no clipboard the copy button explains how to copy and does not say Copied', async () => {
    Object.defineProperty(navigator, 'clipboard', { value: undefined, configurable: true });
    open();
    await flushPromises();

    q('[data-copy-secret]')?.click();
    await flushPromises();

    const status = q('[data-copy-status]');

    expect(status?.getAttribute('role')).toBe('status');
    expect(status?.textContent).toBe(i18n.global.t('common.copyBlocked'));
    expect(status?.textContent).not.toContain(SECRET);
    expect(q('[data-copy-secret]')?.textContent).not.toContain('Copied');
  });
});
