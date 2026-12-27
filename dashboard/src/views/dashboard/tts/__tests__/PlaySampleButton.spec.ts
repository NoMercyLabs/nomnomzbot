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

import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';

import { TooltipProvider } from '@/components/ui/tooltip';
import ReadOnlyScope from '@/components/layout/ReadOnlyScope.vue';
import { i18n } from '@/i18n';

import en from '../i18n/en.json';
import PlaySampleButton from '../PlaySampleButton.vue';

type Release = () => void;

let releaseSample: Release = () => undefined;
const posts: unknown[] = [];
const paused: string[] = [];

const held = vi.hoisted(() => ({ keys: ['tts:voice:test'] as string[], refuse: false }));
const toastError = vi.hoisted(() => vi.fn<(message: string) => void>());

vi.mock('vue-sonner', () => ({
  toast: {
    success: () => undefined,
    error: (message: string) => toastError(message),
    warning: () => undefined,
  },
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => held.keys.includes(key),
  }),
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    POST: async (_path: string, init: { body: unknown }) => {
      posts.push(init.body);

      if (held.refuse) {
        return {
          error: { detail: 'No voice is set up for this channel.' },
          response: { status: 422 },
        };
      }

      await new Promise<void>((resolve) => {
        releaseSample = resolve;
      });

      return {
        data: {
          data: {
            voiceId: 'v1',
            provider: 'edge',
            durationMs: 900,
            audioBase64: 'QUJD',
          },
        },
        response: { status: 200, ok: true },
      };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  posts.length = 0;
  paused.length = 0;
  held.keys = ['tts:voice:test'];
  held.refuse = false;
  toastError.mockClear();
  i18n.global.mergeLocaleMessage('en', en);

  vi.stubGlobal(
    'Audio',
    class {
      constructor(public src: string) {}
      addEventListener(): void {}
      pause(): void {
        paused.push(this.src);
      }

      async play(): Promise<void> {}
    },
  );
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  vi.unstubAllGlobals();
});

function open(): void {
  mounted = mount(
    {
      components: { PlaySampleButton, TooltipProvider },
      template: '<TooltipProvider><PlaySampleButton voice-id="v1" /></TooltipProvider>',
    },
    {
      global: {
        plugins: [
          i18n,
          [
            VueQueryPlugin,
            { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) },
          ],
        ],
      },
    },
  );
}

const button = (): HTMLElement => mounted!.get('[data-voice-play]').element as HTMLElement;
const busy = (): boolean => button().getAttribute('aria-disabled') === 'true';
const state = (): string | null => button().getAttribute('data-state');
const words = (): string => button().textContent?.trim() ?? '';

describe('PlaySampleButton', () => {
  it('is idle with the words Play sample until it is pressed', () => {
    open();

    expect(state()).toBe('idle');
    expect(words()).toBe('Play sample');
    expect(busy()).toBe(false);
  });

  it('stays usable inside a locked read-only scope', async () => {
    mounted = mount(
      {
        components: { ReadOnlyScope, PlaySampleButton },
        template: '<ReadOnlyScope :read-only="true"><PlaySampleButton voice-id="v1" /></ReadOnlyScope>',
      },
      {
        global: {
          plugins: [
            i18n,
            [
              VueQueryPlugin,
              { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) },
            ],
          ],
        },
      },
    );

    expect(mounted.get('fieldset').element.matches(':disabled')).toBe(true);
    expect(button().matches(':disabled')).toBe(false);

    // jsdom's click() refuses any element inside a disabled fieldset; a browser does not for a div.
    button().dispatchEvent(new MouseEvent('click', { bubbles: true }));
    await flushPromises();
    expect(posts).toEqual([{ voiceId: 'v1' }]);
  });

  it('is switched off with a sentence that says why when the test key is missing', async () => {
    held.keys = ['tts:voice:read'];
    open();

    expect(busy()).toBe(true);

    const reason = button().getAttribute('aria-describedby');

    expect(reason).toBeTruthy();

    expect(mounted!.get(`[id="${reason}"]`).text()).toBe(
      'You need the voice test permission to hear a sample.',
    );

    expect(button().hasAttribute('title')).toBe(false);

    button().click();
    button().dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    await flushPromises();

    expect(posts).toEqual([]);
  });

  it('shows the reason of a refused sample once', async () => {
    held.refuse = true;
    open();

    button().click();
    await flushPromises();

    const reason = 'No voice is set up for this channel.';

    expect(toastError.mock.calls).toEqual([
      [`Some of the input is not valid. ${reason} Check it and try again.`],
    ]);

    expect(state()).toBe('idle');
  });

  it('plays from the keyboard with Enter', async () => {
    open();

    button().dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    await flushPromises();
    expect(posts).toEqual([{ voiceId: 'v1' }]);
  });

  it('is disabled and busy while the bot makes the sample, then plays with a Stop label', async () => {
    open();

    button().click();
    await flushPromises();
    // No text: the bot speaks the voice's own introduction.
    expect(posts).toEqual([{ voiceId: 'v1' }]);
    expect(state()).toBe('loading');
    expect(busy()).toBe(true);
    expect(button().getAttribute('aria-busy')).toBe('true');

    releaseSample();
    await flushPromises();
    expect(state()).toBe('playing');
    expect(words()).toBe('Stop');
    expect(busy()).toBe(false);
  });

  it('stops the audio and goes back to idle when pressed while playing', async () => {
    open();
    button().click();
    await flushPromises();
    releaseSample();
    await flushPromises();

    button().click();
    await flushPromises();

    expect(paused).toEqual(['data:audio/mpeg;base64,QUJD']);
    expect(state()).toBe('idle');
    expect(posts).toHaveLength(1);
  });

  it('can hide its words and keep a name for screen readers', () => {
    mounted = mount(PlaySampleButton, {
      props: { voiceId: 'v1', compact: true },
      global: { plugins: [i18n, [VueQueryPlugin, { queryClient: new QueryClient() }]] },
    });

    expect(words()).toBe('');
    expect(button().getAttribute('aria-label')).toBe('Play a sample of v1');
  });

  it('stays readable without words: a 36px button with a 20px icon', () => {
    mounted = mount(PlaySampleButton, {
      props: { voiceId: 'v1', compact: true },
      global: { plugins: [i18n, [VueQueryPlugin, { queryClient: new QueryClient() }]] },
    });

    expect(button().classList).toContain('size-9');
    expect(button().querySelector('svg')?.classList).toContain('size-5');
  });
});
