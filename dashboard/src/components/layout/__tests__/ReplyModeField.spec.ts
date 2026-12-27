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

import ReplyModeField from '@/components/layout/ReplyModeField.vue';
import { i18n } from '@/i18n';
import type { PickedTarget } from '@/lib/bindingTarget';

type NewPipeline = { name: string; steps: { action: { type: string } }[] };

const created = vi.hoisted(() => vi.fn<(body: NewPipeline) => Promise<{ id: string }>>());

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('chan-1') }),
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: (): boolean => true }),
}));

vi.mock('@/api/commands', () => ({
  useCommands: () => ({ data: ref([]) }),
}));

function action(type: string, category: string) {
  return {
    type,
    category: { key: category },
    description: { key: type },
    fields: [],
  };
}

vi.mock('@/api/pipelines', () => ({
  PICKER_KINDS: [],
  usePipelineCatalog: () => ({
    data: ref({
      actions: [
        action('play_sound', 'pipeline.category.media'),
        action('send_message', 'pipeline.category.chat'),
        action('song_skip', 'pipeline.category.media'),
      ],
    }),
  }),
  usePipelines: () => ({ data: ref([]) }),
  usePipeline: () => ({ data: ref(undefined) }),
  useSavePipeline: () => ({ isPending: ref(false), mutateAsync: vi.fn<() => Promise<void>>() }),
  useCreatePipeline: () => ({ isPending: ref(false), mutateAsync: created }),
}));

beforeEach(() => {
  created.mockReset();
  created.mockResolvedValue({ id: 'p-new' });
  Element.prototype.hasPointerCapture = (): boolean => false;
  Element.prototype.releasePointerCapture = (): void => undefined;
  Element.prototype.scrollIntoView = (): void => undefined;
});

let mounted: VueWrapper | null = null;

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

function mountField(props: Record<string, unknown> = {}): VueWrapper {
  mounted = mount(ReplyModeField, {
    attachTo: document.body,
    props: {
      mode: 'full',
      target: null,
      newPipelineName: '!hello',
      ...props,
    },
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient: new QueryClient() }]] },
  });

  return mounted;
}

function paletteRow(type: string): HTMLElement | null {
  return document.body.querySelector<HTMLElement>(`[data-palette-action="${type}"]`);
}

async function settle(): Promise<void> {
  await flushPromises();
  await flushPromises();
}

// The words of the palette load on first use, so the first mount waits for them.
async function paletteShown(): Promise<void> {
  await vi.waitFor(() => expect(document.body.querySelector('[data-step-palette]')).not.toBeNull());
  await settle();
}

// The switch gets its words after the mount, so the press waits for the option.
async function press(label: string): Promise<void> {
  const option = (): HTMLElement | undefined =>
    [...document.body.querySelectorAll<HTMLElement>('[data-segment]')]
      .find((segment) => segment.textContent?.trim() === label);

  await vi.waitFor(() => expect(option()).toBeDefined());
  option()!.click();
  await settle();
}

function lastBound(wrapper: VueWrapper): PickedTarget | null {
  const events: unknown[][] = wrapper.emitted('update:target') ?? [];

  return events.at(-1)![0] as PickedTarget | null;
}

describe('the shared reaction switch', () => {
  it('names its second option Actions', async () => {
    mountField({ mode: 'simple' });
    await settle();

    const labels = Array.from(document.body.querySelectorAll('[role="radio"], [role="tab"], button'))
      .map((node) => node.textContent?.trim());

    expect(labels).toContain('Actions');
    expect(labels).not.toContain('Pipeline');
  });

  // Owner 2026-12-06: "we definitely need the pipeline selector. It has been there since the beginning".
  it('shows the pipeline selector first under Actions, with the palette closed', async () => {
    mountField();
    await settle();

    expect(document.body.querySelector('[data-target-picker]')).not.toBeNull();
    expect(document.body.querySelector('[data-step-palette]')).toBeNull();
    expect(document.body.querySelector('[data-reply-build]')).not.toBeNull();
  });

  it('opens the whole action catalog from the quiet link, and goes back to the selector', async () => {
    mountField();
    await settle();
    document.body.querySelector<HTMLElement>('[data-reply-build]')!.click();
    await paletteShown();

    expect(paletteRow('play_sound')?.textContent?.trim()).toBe('Play sound');
    expect(document.body.querySelector('[data-target-picker]')).toBeNull();

    document.body.querySelector<HTMLElement>('[data-reply-existing]')!.click();
    await settle();

    expect(document.body.querySelector('[data-target-picker]')).not.toBeNull();
    expect(document.body.querySelector('[data-step-palette]')).toBeNull();
  });

  it('shows the whole action catalog at once, with no picker to open', async () => {
    mountField();
    await settle();
    document.body.querySelector<HTMLElement>('[data-reply-build]')!.click();
    await paletteShown();

    expect(paletteRow('play_sound')?.textContent?.trim()).toBe('Play sound');
    expect(paletteRow('send_message')?.textContent?.trim()).toBe('Send message');
    expect(paletteRow('song_skip')?.textContent?.trim()).toBe('Skip song');
    expect(document.body.querySelector('[data-slot="popover-content"]')).toBeNull();
  });

  it('creates a pipeline with the first picked action and binds it', async () => {
    const wrapper = mountField();

    await settle();
    document.body.querySelector<HTMLElement>('[data-reply-build]')!.click();
    await paletteShown();

    paletteRow('play_sound')!.click();
    await settle();

    const made = created.mock.calls.at(0)?.[0];

    expect(made?.name).toBe('!hello');
    expect(made?.steps.map((step) => step.action.type)).toEqual(['play_sound']);
    expect(lastBound(wrapper)).toEqual({ kind: 'pipeline', id: 'p-new' });
  });

  it('shows the picked pipeline again after a look at Random reply', async () => {
    const wrapper = mountField({ target: { kind: 'pipeline', id: 'p-1' } });

    await press('Random reply');

    expect(lastBound(wrapper)?.actionType).toBe('send_random_message');

    await press('Actions');

    expect(lastBound(wrapper)).toEqual({ kind: 'pipeline', id: 'p-1' });
  });

  it('forgets what it kept once the form puts another target in', async () => {
    const wrapper = mountField({ target: { kind: 'pipeline', id: 'p-1' } });

    await press('Random reply');

    await wrapper.setProps({
      target: {
        kind: 'action',
        id: '',
        actionType: 'run_code',
        params: {},
      },
    });

    await press('Actions');

    expect(lastBound(wrapper)).toBeNull();
  });
});
