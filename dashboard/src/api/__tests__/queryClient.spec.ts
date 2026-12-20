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

import { MutationObserver, type MutationObserverOptions } from '@tanstack/vue-query';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { queryClient, selfHandledMutation } from '@/api/queryClient';
import { errorText } from '@/lib/errors';

const toasts = vi.hoisted(() => ({ errors: [] as string[] }));

vi.mock('@/composables/useActionToast', () => ({
  toastError: (message: string): void => {
    toasts.errors.push(message);
  },
}));

type FailingOptions = Partial<MutationObserverOptions<void, Error, void>>;

async function runFailing(options: FailingOptions): Promise<void> {
  const observer = new MutationObserver<void, Error, void>(queryClient, {
    mutationFn: async (): Promise<void> => {
      throw new Error('The server refused this.');
    },
    ...options,
  });

  await observer.mutate().catch(() => undefined);
  await settle();
}

// The default message waits one macrotask so a catch clause can claim the error first.
async function settle(): Promise<void> {
  await new Promise<void>((resolve) => {
    setTimeout(resolve, 0);
  });
}

describe('the default mutation failure message', () => {
  beforeEach(() => {
    toasts.errors.length = 0;
  });

  it('shows the reason when a mutation fails and nothing else handles it', async () => {
    await runFailing({});

    expect(toasts.errors).toEqual(['The server refused this.']);
  });

  it('stays silent for a mutation that marks itself as handling its own error', async () => {
    await runFailing({ meta: selfHandledMutation });

    expect(toasts.errors).toEqual([]);
  });

  it('stays silent for a mutation that has its own onError, so the person reads one message', async () => {
    const own: string[] = [];

    await runFailing({
      onError: (error: Error): void => {
        own.push(error.message);
      },
    });

    expect(own).toEqual(['The server refused this.']);
    expect(toasts.errors).toEqual([]);
  });

  it('stays silent when the call site passes its own onError to mutate', async () => {
    const own: string[] = [];
    const observer = new MutationObserver<void, Error, void>(queryClient, {
      mutationFn: async (): Promise<void> => {
        throw new Error('The server refused this.');
      },
    });

    // A component subscribes to its mutation; the call-site callbacks fire only for a subscriber.
    observer.subscribe(() => undefined);

    await observer
      .mutate(undefined, {
        onError: (error: Error): void => {
          own.push(error.message);
        },
      })
      .catch(() => undefined);

    expect(own).toEqual(['The server refused this.']);
    expect(toasts.errors).toEqual([]);
  });

  it('stays silent when a catch clause shows the error itself with errorText, so the person reads one message', async () => {
    const shown: string[] = [];
    const observer = new MutationObserver<void, Error, void>(queryClient, {
      mutationFn: async (): Promise<void> => {
        throw new Error('The server refused this.');
      },
    });

    try {
      await observer.mutate();
    } catch (failure) {
      shown.push(errorText(failure, (key: string): string => key));
    }

    await settle();

    expect(shown).toEqual(['The server refused this.']);
    expect(toasts.errors).toEqual([]);
  });

  it('still shows the reason when the catch clause only says a bare "failed"', async () => {
    const shown: string[] = [];
    const observer = new MutationObserver<void, Error, void>(queryClient, {
      mutationFn: async (): Promise<void> => {
        throw new Error('The server refused this.');
      },
    });

    try {
      await observer.mutate();
    } catch {
      shown.push('failed');
    }

    await settle();

    expect(shown).toEqual(['failed']);
    expect(toasts.errors).toEqual(['The server refused this.']);
  });

  it('still shows the reason on a later call without a call-site onError', async () => {
    const observer = new MutationObserver<void, Error, void>(queryClient, {
      mutationFn: async (): Promise<void> => {
        throw new Error('The server refused this.');
      },
    });

    observer.subscribe(() => undefined);

    await observer.mutate(undefined, { onError: () => undefined }).catch(() => undefined);
    await observer.mutate().catch(() => undefined);
    await settle();

    expect(toasts.errors).toEqual(['The server refused this.']);
  });
});
