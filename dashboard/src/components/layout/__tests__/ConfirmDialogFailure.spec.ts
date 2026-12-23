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

import { MutationObserver, useMutation, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent, h, ref, type Ref } from 'vue';

import { queryClient } from '@/api/queryClient';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import { i18n } from '@/i18n';
import { errorText } from '@/lib/errors';

const toasts = vi.hoisted(() => ({ errors: [] as string[] }));

vi.mock('@/composables/useActionToast', () => ({
  toastError: (message: string): void => {
    toasts.errors.push(message);
  },
}));

const refusal = 'The server refused this.';

let mounted: VueWrapper | null = null;

beforeEach(() => {
  toasts.errors.length = 0;
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

interface CallerState {
  open: Ref<boolean>;
  ownError: Ref<string | undefined>;
}

// A page that owns the dialog the way the real callers do: v-model:open, an optional own error
// line, and a confirm handler that runs its mutation.
async function mountCaller(
  handler: (state: CallerState) => () => unknown,
): Promise<HTMLButtonElement> {
  const Caller = defineComponent({
    setup() {
      const state = {
        open: ref(true),
        ownError: ref<string | undefined>(undefined),
      };
      const press = handler(state);

      return () => h(ConfirmDialog, {
        open: state.open.value,
        'onUpdate:open': (value: boolean): void => {
          state.open.value = value;
        },
        title: 'Delete it?',
        action: 'Delete',
        error: state.ownError.value,
        onConfirm: press,
      });
    },
  });

  mounted = mount(Caller, {
    attachTo: document.body,
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] },
  });

  await flushPromises();

  return document.body.querySelector('[data-confirm-action]') as HTMLButtonElement;
}

async function refuse(): Promise<void> {
  throw new Error(refusal);
}

// A server that answers only when the test says so.
function slowRefusal() {
  let answer = (): void => undefined;
  const pending = new Promise<void>((_resolve, reject) => {
    answer = (): void => {
      reject(new Error(refusal));
    };
  });

  return {
    mutationFn: async (): Promise<void> => pending,
    answer: (): void => {
      answer();
    },
  };
}

async function pause(ms: number): Promise<void> {
  await new Promise<void>((resolve) => {
    setTimeout(resolve, ms);
  });
}

// The toast has its own timer, which starts only after the mutation failed. Timers of one length fire in
// the order they were set, so the later pauses always end after that toast.
async function wait(ms: number): Promise<void> {
  await pause(ms);
  await pause(0);
  await pause(0);
  await flushPromises();
}

function errorLine(): string | undefined {
  return document.body.querySelector('[data-confirm-error]')?.textContent ?? undefined;
}

function dialogOpen(): boolean {
  return document.body.querySelector('[role="alertdialog"]') !== null;
}

describe('a confirm whose mutation the server refuses', () => {
  it('stays open, shows the reason on its error line, and raises no toast', async () => {
    const action = await mountCaller(() => {
      const { mutate } = useMutation({ mutationFn: refuse });

      return () => {
        mutate();
      };
    });

    action.click();
    await wait(0);

    expect(errorLine()).toContain(refusal);
    expect(dialogOpen()).toBe(true);
    expect(toasts.errors).toEqual([]);
  });

  it('shows the reason in a toast when the caller closes the dialog in onSettled', async () => {
    const action = await mountCaller(({ open }) => {
      const { mutate } = useMutation({ mutationFn: refuse });

      return () => {
        mutate(undefined, {
          onSettled: () => {
            open.value = false;
          },
        });
      };
    });

    action.click();
    await wait(0);

    expect(dialogOpen()).toBe(false);
    expect(toasts.errors).toEqual([refusal]);
  });

  it('shows one message when the hook waits on a refetch and the catch fills the line', async () => {
    const action = await mountCaller(({ open, ownError }) => {
      const { mutateAsync } = useMutation({
        mutationFn: refuse,
        onSettled: async () => pause(20),
      });

      return async () => {
        try {
          await mutateAsync();
          open.value = false;
        } catch (failure) {
          ownError.value = errorText(failure, (key: string): string => key);
        }
      };
    });

    action.click();
    await wait(40);

    expect(errorLine()).toContain(refusal);
    expect(dialogOpen()).toBe(true);
    expect(toasts.errors).toEqual([]);
  });

  it('shows the reason in a toast when the page is gone before the server answers', async () => {
    const server = slowRefusal();
    const own: string[] = [];
    const action = await mountCaller(() => {
      const { mutate } = useMutation({ mutationFn: server.mutationFn });

      return () => {
        mutate(undefined, {
          onError: (failure) => {
            own.push(failure.message);
          },
        });
      };
    });

    action.click();
    await flushPromises();
    mounted?.unmount();
    mounted = null;
    server.answer();
    await wait(0);

    expect(own).toEqual([]);
    expect(toasts.errors).toEqual([refusal]);
  });

  it('keeps its line empty when the call-site onError says the failure itself', async () => {
    const own: string[] = [];
    const action = await mountCaller(() => {
      const { mutate } = useMutation({ mutationFn: refuse });

      return () => {
        mutate(undefined, {
          onError: (failure) => {
            own.push(failure.message);
          },
        });
      };
    });

    action.click();
    await wait(0);

    expect(own).toEqual([refusal]);
    expect(errorLine()).toBeUndefined();
    expect(toasts.errors).toEqual([]);
  });

  it('leaves a later failure of another mutation to the toast once its own succeeded', async () => {
    let autoSave = async (): Promise<void> => undefined;
    const action = await mountCaller(() => {
      const { mutate } = useMutation({ mutationFn: async (): Promise<void> => undefined });
      const save = useMutation({
        mutationFn: async (): Promise<void> => {
          throw new Error('Auto-save refused.');
        },
      });

      autoSave = async (): Promise<void> => {
        await save.mutateAsync().catch(() => undefined);
      };

      return () => {
        mutate();
      };
    });

    action.click();
    await wait(0);
    await autoSave();
    await wait(0);

    expect(errorLine()).toBeUndefined();
    expect(dialogOpen()).toBe(true);
    expect(toasts.errors).toEqual(['Auto-save refused.']);
  });

  it('ignores a failure that happens before the person pressed the red button', async () => {
    await mountCaller(() => () => undefined);

    const unrelated = new MutationObserver<void, Error, void>(queryClient, { mutationFn: refuse });

    await unrelated.mutate().catch(() => undefined);
    await wait(0);

    expect(errorLine()).toBeUndefined();
    expect(toasts.errors).toEqual([refusal]);
  });
});
