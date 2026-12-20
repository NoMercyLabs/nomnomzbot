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

import { MutationObserver } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { queryClient } from '@/api/queryClient';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import { i18n } from '@/i18n';

const toasts = vi.hoisted(() => ({ errors: [] as string[] }));

vi.mock('@/composables/useActionToast', () => ({
  toastError: (message: string): void => {
    toasts.errors.push(message);
  },
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  toasts.errors.length = 0;
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

function refusingMutation(): MutationObserver<void, Error, void> {
  return new MutationObserver<void, Error, void>(queryClient, {
    mutationFn: async (): Promise<void> => {
      throw new Error('The server refused this.');
    },
  });
}

async function openDialog(): Promise<HTMLButtonElement> {
  mounted = mount(ConfirmDialog, {
    props: {
      open: true,
      title: 'Delete it?',
      action: 'Delete',
    },
    attachTo: document.body,
    global: { plugins: [i18n] },
  });

  await flushPromises();

  return document.body.querySelector('[data-confirm-action]') as HTMLButtonElement;
}

async function settle(): Promise<void> {
  await new Promise<void>((resolve) => {
    setTimeout(resolve, 0);
  });

  await flushPromises();
}

describe('a confirm whose mutation the server refuses', () => {
  it('stays open, shows the reason on its error line, and raises no toast', async () => {
    const action = await openDialog();

    action.click();
    await refusingMutation().mutate().catch(() => undefined);
    await settle();

    const line = document.body.querySelector('[data-confirm-error]');

    expect(line?.textContent).toContain('The server refused this.');
    expect(document.body.querySelector('[role="alertdialog"]')).not.toBeNull();
    expect(toasts.errors).toEqual([]);
  });

  it('ignores a failure that happens before the person pressed the red button', async () => {
    await openDialog();

    await refusingMutation().mutate().catch(() => undefined);
    await settle();

    expect(document.body.querySelector('[data-confirm-error]')).toBeNull();
    expect(toasts.errors).toEqual(['The server refused this.']);
  });
});
