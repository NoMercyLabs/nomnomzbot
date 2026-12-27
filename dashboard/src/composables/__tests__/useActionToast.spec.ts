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

import { beforeEach, describe, expect, it, vi } from 'vitest';

import { errorToast, toastSuccess, toastWithUndo } from '../useActionToast';

interface ToastOptions {
  description?: string;
  closeButton?: boolean;
  duration?: number;
  action?: { label: string; onClick: () => void };
}

const success = vi.fn<(message: string, options?: ToastOptions) => void>();
const error = vi.fn<(message: string, options?: ToastOptions) => void>();

vi.mock('vue-sonner', () => ({
  toast: {
    success: (message: string, options?: ToastOptions): void => success(message, options),
    error: (message: string, options?: ToastOptions): void => error(message, options),
  },
}));

vi.mock('@/i18n', () => ({
  i18n: { global: { t: (key: string): string => key } },
}));

describe('action toast', () => {
  beforeEach(() => {
    success.mockClear();
    error.mockClear();
  });

  it('passes the undo label, the click callback and a 10 second duration to the success toast', () => {
    const onUndo = vi.fn<() => void>();

    toastWithUndo('Deleted', onUndo);

    expect(success).toHaveBeenCalledTimes(1);
    const message = success.mock.lastCall?.[0];
    const options = success.mock.lastCall?.[1];

    expect(message).toBe('Deleted');
    expect(options?.duration).toBe(10000);
    expect(options?.action?.label).toBe('common.flow.undo');

    options?.action?.onClick();

    expect(onUndo).toHaveBeenCalledTimes(1);
  });

  it('says what failed and why, offers a retry, and stays until the person closes it', () => {
    const onRetry = vi.fn<() => void>();

    errorToast({
      what: 'Timer Hydrate was not saved.',
      error: new Error('The name is taken.'),
      retry: onRetry,
    });

    const message = error.mock.lastCall?.[0];
    const options = error.mock.lastCall?.[1];

    expect(message).toBe('Timer Hydrate was not saved.');
    expect(options?.description).toBe('The name is taken.');
    expect(options?.duration).toBe(Infinity);
    expect(options?.closeButton).toBe(true);
    expect(options?.action?.label).toBe('common.flow.retry');

    options?.action?.onClick();

    expect(onRetry).toHaveBeenCalledTimes(1);
  });

  it('keeps a plain toast free of a button and a custom duration', () => {
    toastSuccess('Saved');

    expect(success).toHaveBeenCalledWith('Saved', undefined);
  });
});
