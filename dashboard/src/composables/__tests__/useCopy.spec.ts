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

import { afterEach, describe, expect, it, vi } from 'vitest';

import { useCopy } from '@/composables/useCopy';
import { i18n } from '@/i18n';

const SECRET = 'nnz_live_SECRET_VALUE_123';

function setClipboard(value: unknown): void {
  Object.defineProperty(navigator, 'clipboard', { value, configurable: true });
}

afterEach(() => {
  vi.useRealTimers();
  vi.restoreAllMocks();
});

describe('useCopy', () => {
  it('puts the text on the clipboard and says copied', async () => {
    const writeText = vi.fn<(text: string) => Promise<void>>(async () => undefined);

    setClipboard({ writeText });
    const { copy, copied, failed, message } = useCopy();

    expect(await copy(SECRET)).toBe(true);
    expect(writeText).toHaveBeenCalledWith(SECRET);
    expect(copied.value).toBe(true);
    expect(failed.value).toBe(false);
    expect(message.value).toBe(i18n.global.t('common.copied'));
  });

  it('with no clipboard (plain http) it fails, explains how to copy and never prints the secret', async () => {
    setClipboard(undefined);
    const { copy, copied, failed, message } = useCopy();

    expect(await copy(SECRET)).toBe(false);
    expect(copied.value).toBe(false);
    expect(failed.value).toBe(true);
    expect(message.value).toContain('https');
    expect(message.value).not.toContain('Select the text');
    expect(message.value).not.toContain(SECRET);
  });

  it('says to select the text only when the caller shows that text', async () => {
    setClipboard(undefined);
    const { copy, message } = useCopy({ shown: true });

    await copy(SECRET);

    expect(message.value).toBe(i18n.global.t('common.copyBlocked'));
    expect(message.value).toContain('Select the text');
  });

  it('a clipboard that refuses is a failure, not a Copied', async () => {
    const refuse = vi.fn<(text: string) => Promise<void>>(
      async () => Promise.reject(new Error(`denied ${SECRET}`)),
    );

    setClipboard({ writeText: refuse });
    const { copy, copied, failed, message } = useCopy();

    expect(await copy(SECRET)).toBe(false);
    expect(copied.value).toBe(false);
    expect(failed.value).toBe(true);
    expect(message.value).not.toContain(SECRET);
  });

  it('keeps the explanation on screen longer than Copied', async () => {
    vi.useFakeTimers();
    setClipboard(undefined);
    const { copy, failed } = useCopy();

    await copy(SECRET);
    await vi.advanceTimersByTimeAsync(2100);

    expect(failed.value).toBe(true);

    await vi.advanceTimersByTimeAsync(6000);

    expect(failed.value).toBe(false);
  });

  it('turns back to idle after a moment', async () => {
    vi.useFakeTimers();
    setClipboard({ writeText: vi.fn<(text: string) => Promise<void>>(async () => undefined) });
    const { copy, copied, message } = useCopy();

    await copy(SECRET);
    await vi.advanceTimersByTimeAsync(2100);

    expect(copied.value).toBe(false);
    expect(message.value).toBe('');
  });
});
