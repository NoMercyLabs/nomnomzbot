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

import type { JsonObject } from '@/lib/json';

import { captureRecap, withCapturer } from '../recapCapture';
import { pngSize } from '../recapExport';
import { pngOf, says } from './recapFrameFake';

afterEach(() => {
  vi.useRealTimers();
  document.body.innerHTML = '';
});

// A frame that hands each request to the test.
function frameWindow(onAsk: (target: Window, id: string) => void): Window {
  const frame = document.createElement('iframe');

  document.body.append(frame);
  const target = frame.contentWindow!;

  vi.spyOn(target, 'postMessage').mockImplementation((message: { __nnzCapture: JsonObject }) => {
    onAsk(target, String(message.__nnzCapture.id));
  });

  return target;
}

const size = { width: 2560, height: 1440 };

describe('captureRecap', () => {
  it('gives the picture the frame answers, at the size of the stream', async () => {
    const target = frameWindow((source, id) =>
      says(source, { __nnzCaptured: { id, url: pngOf(2560, 1440) } }));

    expect(pngSize(await captureRecap(target, size))).toEqual(size);
  });

  it('ignores an answer from another window and an answer to another request', async () => {
    const target = frameWindow((source, id) => {
      says(window, { __nnzCaptured: { id, url: pngOf(1, 1) } });
      says(source, { __nnzCaptured: { id: 'older', url: pngOf(2, 2) } });
      says(source, { __nnzCaptured: { id, url: pngOf(2560, 1440) } });
    });

    expect(pngSize(await captureRecap(target, size))).toEqual(size);
  });

  it('refuses a picture of another size', async () => {
    const target = frameWindow((source, id) =>
      says(source, { __nnzCaptured: { id, url: pngOf(1000, 500) } }));

    await expect(captureRecap(target, size)).rejects.toThrow(/1000x500.*2560x1440/);
  });

  it('passes on why the frame could not draw', async () => {
    const target = frameWindow((source, id) =>
      says(source, { __nnzCaptured: { id, error: 'The recap drew nothing.' } }));

    await expect(captureRecap(target, size)).rejects.toThrow('The recap drew nothing.');
  });

  it('gives up on a frame that never answers', async () => {
    vi.useFakeTimers();
    const capture = captureRecap(frameWindow(() => undefined), size);

    await Promise.all([
      expect(capture).rejects.toThrow(/in time/),
      vi.advanceTimersByTimeAsync(30_000),
    ]);
  });
});

describe('withCapturer', () => {
  it('adds one script after the page, which nothing inside it can close early', () => {
    const page = withCapturer('<p>recap</p>');

    expect(page.startsWith('<p>recap</p><script>')).toBe(true);
    expect(page.match(/<\/script/g)).toHaveLength(1);
    expect(page.endsWith('</script>')).toBe(true);
  });
});
