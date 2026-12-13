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

// Stoney 2026-12-13: "the only thing that we need is loop on or loop off."
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { effectScope, nextTick, ref, type EffectScope, type Ref } from 'vue';

import type { WidgetPreview } from '@/components/code-editor/preview/useWidgetPreview';

import { createSampleLoops } from '../components/sampleLoops';
import { useSampleLoop } from '../components/useSampleLoop';

let scope: EffectScope | null = null;

beforeEach(() => {
  vi.useFakeTimers();
});

afterEach(() => {
  scope?.stop();
  scope = null;
  vi.useRealTimers();
});

async function run(looping: Ref<boolean>) {
  const fired: string[] = [];
  const events = ref<string[]>([]);
  const preview = {
    events,
    fire: (type: string): void => {
      fired.push(type);
    },
  } as unknown as WidgetPreview;

  scope = effectScope();
  scope.run(() => useSampleLoop(preview, (type: string) => ({ type }), looping));
  events.value = ['channel.follow', 'channel.raid'];
  await nextTick();

  return fired;
}

describe('canvas sample loop', () => {
  it('leaves a widget idle while its loop is off: nothing fires without a Test click', async () => {
    const fired = await run(ref(false));

    await vi.advanceTimersByTimeAsync(10_000);

    expect(fired).toEqual([]);
  });

  it('feeds every event when the loop turns on, then one every few seconds, until it turns off', async () => {
    const looping = ref(false);
    const fired = await run(looping);

    looping.value = true;
    await nextTick();
    await vi.advanceTimersByTimeAsync(10_000);

    expect(fired.slice(0, 2)).toEqual(['channel.follow', 'channel.raid']);
    expect(fired.length).toBeGreaterThanOrEqual(5);

    looping.value = false;
    await nextTick();
    const before = fired.length;

    await vi.advanceTimersByTimeAsync(10_000);

    expect(fired).toHaveLength(before);
  });
});

describe('loop switches', () => {
  it('start off for every widget and switch per widget', () => {
    const loops = createSampleLoops();

    expect(loops.isOn('w1')).toBe(false);

    loops.set('w1', true);

    expect(loops.isOn('w1')).toBe(true);
    expect(loops.isOn('w2')).toBe(false);

    loops.set('w1', false);

    expect(loops.isOn('w1')).toBe(false);
  });
});
