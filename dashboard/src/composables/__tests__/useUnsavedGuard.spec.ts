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

import { describe, expect, it, vi } from 'vitest';

import { createUnsavedGuard, type UnsavedSource } from '@/composables/useUnsavedGuard';

function editor(saved: boolean) {
  const save = vi.fn<() => Promise<boolean>>(() => Promise.resolve(saved));
  const discard = vi.fn<() => void>();

  return {
    source: {
      dirty: () => true,
      save,
      discard,
    },
    save,
    discard,
  } as const satisfies {
    source: UnsavedSource;
    save: ReturnType<typeof vi.fn>;
    discard: ReturnType<typeof vi.fn>;
  };
}

describe('the unsaved guard', () => {
  it('lets the person leave without asking when nothing is typed', async () => {
    const guard = createUnsavedGuard();

    guard.register({
      dirty: () => false,
      save: () => Promise.resolve(true),
      discard: () => undefined,
    });

    expect(await guard.request()).toBe(true);
    expect(guard.asking.value).toBe(false);
  });

  it('asks while work is typed, and Stay keeps it untouched', async () => {
    const guard = createUnsavedGuard();
    const typed = editor(true);

    guard.register(typed.source);
    const answer = guard.request();

    expect(guard.asking.value).toBe(true);

    await guard.choose('stay');

    expect(await answer).toBe(false);
    expect(guard.asking.value).toBe(false);
    expect(typed.discard).not.toHaveBeenCalled();
    expect(typed.save).not.toHaveBeenCalled();
  });

  it('Discard puts the saved copy back and lets the person leave', async () => {
    const guard = createUnsavedGuard();
    const typed = editor(true);

    guard.register(typed.source);
    const answer = guard.request();

    await guard.choose('discard');

    expect(await answer).toBe(true);
    expect(typed.discard).toHaveBeenCalledOnce();
    expect(typed.save).not.toHaveBeenCalled();
  });

  it('Save sends the work and lets the person leave once it was saved', async () => {
    const guard = createUnsavedGuard();
    const typed = editor(true);

    guard.register(typed.source);
    const answer = guard.request();

    await guard.choose('save');

    expect(await answer).toBe(true);
    expect(typed.save).toHaveBeenCalledOnce();
  });

  it('keeps the person where they are when the save is refused', async () => {
    const guard = createUnsavedGuard();
    const typed = editor(false);

    guard.register(typed.source);
    const answer = guard.request();

    await guard.choose('save');

    expect(await answer).toBe(false);
    expect(guard.asking.value).toBe(false);
  });

  it('does not ask a second time for the leave that the answer allowed', async () => {
    const guard = createUnsavedGuard();
    const typed = editor(true);

    guard.register(typed.source);
    const first = guard.request();

    await guard.choose('discard');
    await first;

    expect(guard.isDirty()).toBe(false);
    expect(await guard.request()).toBe(true);
    expect(guard.asking.value).toBe(false);
  });

  it('forgets an editor that is gone', async () => {
    const guard = createUnsavedGuard();
    const unregister = guard.register(editor(true).source);

    unregister();

    expect(guard.isDirty()).toBe(false);
    expect(await guard.request()).toBe(true);
  });
});
