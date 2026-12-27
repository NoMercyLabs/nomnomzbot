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
import { ref } from 'vue';

import { useUndoOffer } from '../useUndoOffer';

interface ToastOptions {
  action?: { onClick: () => void };
}

const shown = vi.hoisted(() => ({
  success: vi.fn<(message: string, options?: ToastOptions) => number>(() => 7),
  error: vi.fn<(message: string) => number>(() => 8),
  dismiss: vi.fn<(id: number) => void>(),
}));

vi.mock('vue-sonner', () => ({ toast: shown }));
vi.mock('vue-i18n', () => ({ useI18n: () => ({ t: (key: string): string => key }) }));

vi.mock('@/i18n', () => ({
  i18n: { global: { t: (key: string): string => key } },
}));

const pressUndo = (): void => shown.success.mock.lastCall?.[1]?.action?.onClick();

describe('the undo of an action on a person', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('takes the Undo of a timeout away once the person is banned', () => {
    const { offer, withdraw } = useUndoOffer(ref('c1'));

    offer({
      about: 'timeout:twitch:u1',
      message: 'Timed out',
      undo: vi.fn<() => void>(),
    });

    withdraw('timeout:twitch:u1');

    expect(shown.dismiss).toHaveBeenCalledWith(7);
  });

  it('undoes in the channel it was made in, and never in another one', () => {
    const channel = ref('c1');
    const undo = vi.fn<() => void>();
    const { offer } = useUndoOffer(channel);

    offer({
      about: 'timeout:twitch:u1',
      message: 'Timed out',
      undo,
    });

    channel.value = 'c2';
    pressUndo();
    expect(undo).not.toHaveBeenCalled();
    expect(shown.error).toHaveBeenCalledTimes(1);

    channel.value = 'c1';
    pressUndo();
    expect(undo).toHaveBeenCalledTimes(1);
  });
});
