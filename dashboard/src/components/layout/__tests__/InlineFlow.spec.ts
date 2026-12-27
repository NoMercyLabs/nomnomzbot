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
import { h } from 'vue';

import {
  BackHost,
  expectStepAdded,
  expectStepPopped,
  position,
  pressBack,
  settle,
  startHistory,
  steps,
} from '@/__tests__/backHistory';
import InlineFlow from '@/components/layout/InlineFlow.vue';
import type { InlineFlowKind } from '@/composables/useInlineFlow';
import { i18n } from '@/i18n';

let mounted: VueWrapper | null = null;

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  vi.useRealTimers();
});

function flow(props: Record<string, unknown>): VueWrapper {
  mounted = mount(InlineFlow, {
    props: { label: 'Clear the queue', ...props } as { kind: InlineFlowKind; label: string },
    slots: { default: '<button type="button" data-opener>Clear queue</button>' },
    attachTo: document.body,
    global: { plugins: [i18n] },
  });

  return mounted;
}

function step(): string | undefined {
  const root: HTMLElement | null = document.body.querySelector('[data-slot="inline-flow"]');

  return root?.dataset.step;
}

function opener(): HTMLButtonElement {
  return document.body.querySelector('[data-opener]') as HTMLButtonElement;
}

function control(act: string): HTMLButtonElement | null {
  return document.body.querySelector(`[data-flow-act="${act}"]`);
}

function press(act: string): void {
  control(act)?.click();
}

function box(): HTMLElement | null {
  return document.body.querySelector('[data-slot="inline-flow-box"]');
}

describe('the inline flow', () => {
  // Stoney, 2026-12-27: the question lay over the Kick row on Home. The browser check is e2e/dialog-fit.spec.ts.
  it('takes the place of the opener, lined up left or at the end of a row', async () => {
    flow({ kind: 'note', text: 'Opens Spotify.' });
    opener().click();
    await flushPromises();
    expect(box()?.classList.contains('justify-start')).toBe(true);
    expect(box()?.classList.contains('absolute')).toBe(false);
    expect(opener().parentElement?.style.display).toBe('none');
    mounted?.unmount();

    flow({
      kind: 'note',
      text: 'Opens Spotify.',
      right: true,
    });

    opener().click();
    await flushPromises();
    expect(box()?.classList.contains('justify-end')).toBe(true);
  });

  it('confirm asks first and runs the action only on the second press', async () => {
    const action = vi.fn<() => void>();

    flow({
      kind: 'confirm',
      ask: 'Clear 12 songs?',
      yes: 'Clear',
      result: 'Queue cleared.',
      action,
    });

    opener().click();
    await flushPromises();

    expect(step()).toBe('ask');
    expect(action).not.toHaveBeenCalled();
    expect(box()?.textContent).toContain('Clear 12 songs?');

    press('ok');
    await flushPromises();

    expect(action).toHaveBeenCalledTimes(1);
    expect(step()).toBe('done');
    expect(box()?.textContent).toContain('Queue cleared.');
  });

  it('Esc backs out of a confirm without running the action and gives back the opener', async () => {
    const action = vi.fn<() => void>();

    flow({
      kind: 'confirm',
      ask: 'Clear 12 songs?',
      result: 'Queue cleared.',
      action,
    });

    opener().click();
    await flushPromises();

    control('back')?.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await flushPromises();

    expect(action).not.toHaveBeenCalled();
    expect(step()).toBe('idle');
    expect(box()).toBeNull();
    expect(document.activeElement).toBe(opener());
  });

  it('Cancel backs out of a confirm without running the action', async () => {
    const action = vi.fn<() => void>();

    flow({
      kind: 'confirm',
      ask: 'Clear 12 songs?',
      action,
    });

    opener().click();
    await flushPromises();

    press('back');
    await flushPromises();

    expect(action).not.toHaveBeenCalled();
    expect(step()).toBe('idle');
  });

  it('run shows pending while the action works, then the result', async () => {
    let finish: () => void = () => {};
    const action = vi.fn<() => Promise<void>>(
      () =>
        new Promise<void>((resolve: () => void) => {
          finish = resolve;
        }),
    );

    flow({
      kind: 'run',
      text: 'Playing the sound',
      result: 'Sound played.',
      action,
    });

    opener().click();
    await flushPromises();

    expect(action).toHaveBeenCalledTimes(1);
    expect(step()).toBe('pending');
    expect(box()?.textContent).toContain('Playing the sound');
    expect(box()?.textContent).not.toContain('Sound played.');

    finish();
    await flushPromises();

    expect(step()).toBe('done');
    expect(box()?.textContent).toContain('Sound played.');
  });

  it('apply runs at once with no question', async () => {
    const action = vi.fn<() => void>();

    flow({
      kind: 'apply',
      result: 'Saved.',
      action,
    });

    opener().click();
    await flushPromises();

    expect(action).toHaveBeenCalledTimes(1);
    expect(step()).toBe('done');
  });

  it('Undo calls the undo handler and restores the start state', async () => {
    const action = vi.fn<() => void>();
    const revert = vi.fn<() => void>();

    flow({
      kind: 'apply',
      result: 'Saved.',
      action,
      revert,
    });

    opener().click();
    await flushPromises();
    expect(control('undo')).not.toBeNull();

    press('undo');
    await flushPromises();

    expect(revert).toHaveBeenCalledTimes(1);
    expect(step()).toBe('idle');
    expect(box()).toBeNull();
    expect(opener().parentElement?.style.display).toBe('');
  });

  it('the Undo window ends: after undoMs the result and Undo are gone and the handler can no longer run', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    const revert = vi.fn<() => void>();

    flow({
      kind: 'apply',
      result: 'Saved.',
      action: vi.fn<() => void>(),
      revert,
      undoMs: 5000,
    });

    opener().click();
    await flushPromises();

    await vi.advanceTimersByTimeAsync(4999);
    expect(step()).toBe('done');
    expect(control('undo')).not.toBeNull();

    await vi.advanceTimersByTimeAsync(2);
    await flushPromises();

    expect(step()).toBe('idle');
    expect(control('undo')).toBeNull();
    expect(revert).not.toHaveBeenCalled();
  });

  it('shows a failure, not a result, when the action rejects', async () => {
    flow({
      kind: 'apply',
      result: 'Saved.',
      action: vi.fn<() => Promise<void>>().mockRejectedValue(new Error('boom')),
    });

    opener().click();
    await flushPromises();

    expect(step()).toBe('failed');
    expect(box()?.textContent).toContain('That did not work.');
    expect(box()?.textContent).not.toContain('Saved.');
    expect(control('undo')).toBeNull();
  });

  it('shows the reason the bot gave when the page passes one for a failure', async () => {
    flow({
      kind: 'run',
      result: 'Sent.',
      failure: 'No such event type.',
      action: vi.fn<() => Promise<void>>().mockRejectedValue(new Error('No such event type.')),
    });

    opener().click();
    await flushPromises();

    expect(step()).toBe('failed');
    expect(box()?.textContent).toContain('No such event type.');
    expect(box()?.textContent).not.toContain('That did not work.');
  });

  // A long answer from the bot ran left over the row title (Overlays, Stoney 2026-10-14: "sigh...").
  it('cuts a long result or failure to one short line and keeps the full text on hover', async () => {
    const long = 'fired hype_train_begin to 1 widget(s), 1 with a browser source open';

    for (const outcome of ['result', 'failure'] as const) {
      flow({
        kind: 'run',
        right: true,
        result: long,
        failure: long,
        action: outcome === 'result'
          ? vi.fn<() => Promise<void>>().mockResolvedValue()
          : vi.fn<() => Promise<void>>().mockRejectedValue(new Error(long)),
      });

      opener().click();
      await flushPromises();

      const message: HTMLElement | null | undefined = box()?.querySelector('[data-flow-message]');

      expect(message?.textContent?.trim()).toBe(long);
      expect(message?.title).toBe(long);
      expect(message?.classList.contains('truncate')).toBe(true);
      expect(message?.classList.contains('max-w-56')).toBe(true);
      mounted?.unmount();
    }
  });

  it('note shows its line and Done, and has no action to run', async () => {
    flow({ kind: 'note', text: 'This page comes later.' });

    opener().click();
    await flushPromises();

    expect(step()).toBe('done');
    expect(box()?.textContent).toContain('This page comes later.');
    expect(control('undo')).toBeNull();

    press('back');
    await flushPromises();
    expect(step()).toBe('idle');
  });
});

// Stoney 2026-11-03: "i want EVERYTHING to have a history state, and a close is a history pop". The question and
// the wait are layers over the page; the opener, the result and a failure are not.
describe('the inline flow in the history', () => {
  async function flowInHistory(props: Record<string, unknown>) {
    const router = await startHistory();

    mounted = mount(BackHost, {
      attachTo: document.body,
      global: { plugins: [router, i18n] },
      slots: {
        default: () =>
          h(InlineFlow, {
            label: 'Clear the queue',
            kind: 'confirm',
            ...props,
          }, {
            default: () => h('button', { type: 'button', 'data-opener': '' }, 'Clear queue'),
          }),
      },
    }) as never;

    await router.isReady();

    return { router, start: position() };
  }

  it('takes a step for the question and Back backs out of it on the same route', async () => {
    const { router, start } = await flowInHistory({});

    opener().click();
    await settle();
    expect(step()).toBe('ask');
    expectStepAdded(router, start);

    await pressBack();
    expect(step()).toBe('idle');
    expect(position()).toBe(start);
    expect(router.currentRoute.value.fullPath).toBe('/chat');
  });

  it('pops the step when its own cancel button backs out', async () => {
    const { router, start } = await flowInHistory({});

    opener().click();
    await settle();
    expectStepAdded(router, start);

    press('back');
    await settle();
    expect(step()).toBe('idle');
    await expectStepPopped(router, start);
  });

  it('keeps the step while the work runs and pops it when the work is done', async () => {
    let finish = (): void => {};

    const action = (): Promise<void> =>
      new Promise((resolve) => {
        finish = resolve;
      });

    const { router, start } = await flowInHistory({ action });

    opener().click();
    await settle();
    press('ok');
    await settle();
    expect(step()).toBe('pending');
    expectStepAdded(router, start);

    finish();
    await settle();
    expect(step()).toBe('done');
    expect(steps()).toBe(0);
    expect(position()).toBe(start);
  });

  it('takes no step for a plain action that never asks', async () => {
    const { start } = await flowInHistory({ kind: 'note', text: 'Opens Spotify.' });

    opener().click();
    await settle();
    expect(step()).toBe('done');
    expect(steps()).toBe(0);
    expect(position()).toBe(start);
  });
});
