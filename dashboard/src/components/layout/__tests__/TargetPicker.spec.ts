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

import TargetPicker from '@/components/layout/TargetPicker.vue';
import { i18n } from '@/i18n';
import type { PickedTarget } from '@/lib/bindingTarget';

const created = vi.hoisted(() => vi.fn<(name: string) => Promise<unknown>>());

type PipelineRow = { id: string; name: string };

const welcome = { id: 'p-1', name: 'Welcome flow' } as const satisfies PipelineRow;
const pipelineList = {
  data: ref<PipelineRow[] | undefined>([welcome]),
  isError: ref(false),
};

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('chan-1') }),
}));

// The steps of a picked pipeline have their own spec (PipelineStepsInline.spec.ts); here the pipeline has not loaded.
vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: (): boolean => false }),
}));

vi.mock('@/api/commands', () => ({
  useCommands: () => ({
    data: ref([
      { id: 'c-1', name: 'hello' },
      { id: 'c-2', name: 'so' },
    ]),
  }),
}));

vi.mock('@/api/pipelines', () => ({
  PICKER_KINDS: [],
  usePipelineCatalog: () => ({
    data: ref({
      actions: [
        {
          type: 'play_sound',
          category: { key: 'pipeline.category.media' },
          description: { key: 'x' },
          fields: [
            {
              name: 'volume',
              kind: 'number',
              required: false,
              repeatable: false,
              description: null,
              templated: false,
              declaresVariable: false,
            },
            {
              name: 'delay',
              kind: 'number',
              required: false,
              repeatable: false,
              description: null,
              templated: true,
              declaresVariable: false,
            },
          ],
        },
        {
          type: 'song_skip',
          category: { key: 'pipeline.category.media' },
          description: { key: 'y' },
          fields: [],
        },
      ],
    }),
  }),
  usePipelines: () => pipelineList,
  usePipeline: () => ({ data: ref(undefined) }),
  useSavePipeline: () => ({ isPending: ref(false), mutateAsync: vi.fn<() => Promise<unknown>>() }),
  useCreatePipeline: () => ({
    isPending: ref(false),
    mutateAsync: created,
  }),
}));

beforeEach(() => {
  created.mockReset();
  pipelineList.data.value = [welcome];
  pipelineList.isError.value = false;
  Element.prototype.hasPointerCapture = (): boolean => false;
  Element.prototype.releasePointerCapture = (): void => undefined;
  Element.prototype.scrollIntoView = (): void => undefined;
});

let mounted: VueWrapper | null = null;

// The picker is unmounted before the page is emptied: a form that redraws later must not find its nodes gone.
afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

function mountPicker(props: Record<string, unknown> = {}): VueWrapper {
  mounted = mount(TargetPicker, {
    attachTo: document.body,
    props: { target: null, ...props },
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient: new QueryClient() }]] },
  });

  return mounted;
}

async function openList(wrapper: VueWrapper): Promise<void> {
  await wrapper.find('[role="combobox"]').trigger('click');
  await flushPromises();
}

function itemWith(text: string): HTMLElement | undefined {
  return Array.from(
    document.querySelectorAll<HTMLElement>('[data-slot="command-item"]'),
  ).find((candidate) => candidate.textContent?.includes(text));
}

async function choose(text: string): Promise<void> {
  itemWith(text)!.click();

  await flushPromises();
}

function emitted(wrapper: VueWrapper): PickedTarget | null {
  const events: unknown[][] = wrapper.emitted('update:target') ?? [];

  return events.at(-1)![0] as PickedTarget | null;
}

describe('the target picker', () => {
  // First on purpose: a later test loads the pipeline words, and this one must find them on its own.
  it('explains a field that takes words in braces in plain words, never the raw key', async () => {
    const wrapper: VueWrapper = mountPicker({
      kinds: ['command', 'action'],
      target: {
        kind: 'action',
        id: '',
        actionType: 'play_sound',
        params: {},
      },
    });

    await vi.waitFor(() => {
      expect(wrapper.find('[data-step-field="delay"]').text()).toContain('Words in braces');
    }, { timeout: 5000 });

    expect(wrapper.text()).not.toContain('dashboard.pipelines');
  });

  it('offers commands and pipelines in their own groups', async () => {
    const wrapper = mountPicker();

    await openList(wrapper);

    const groups = Array.from(
      document.querySelectorAll<HTMLElement>('[data-slot="command-group-heading"]'),
    ).map((label) => label.textContent!.trim());

    expect(groups).toEqual(['Commands', 'Pipelines']);
  });

  it('files an action under its translated category, never the raw key', async () => {
    const wrapper = mountPicker({ kinds: ['action'] });

    await openList(wrapper);

    await vi.waitFor(() => {
      const headings = Array.from(
        document.querySelectorAll<HTMLElement>('[data-slot="command-group-heading"]'),
      ).map((heading) => heading.textContent!.trim());

      expect(headings).toEqual(['Media']);
    }, { timeout: 5000 });

    expect(document.body.textContent).not.toContain('pipeline.category');
  });

  it('gives every row an icon of 20px and a tap height of 36px', async () => {
    const wrapper = mountPicker({ kinds: ['command', 'pipeline', 'action'] });

    await openList(wrapper);

    // The action rows wait for their category words, which load after the list opens; in a full run they
    // arrive later than one flush.
    await vi.waitFor(() => {
      expect(document.querySelectorAll('[data-slot="command-item"]').length).toBeGreaterThan(4);
    }, { timeout: 5000 });

    const rows = Array.from(document.querySelectorAll<HTMLElement>('[data-slot="command-item"]'));
    const bare = rows.filter((row) =>
      row.querySelector('svg.size-5') === null || !row.className.includes('min-h-9'));

    expect(bare).toEqual([]);
  });

  it('gives the Nothing row a 20px icon like the other rows', async () => {
    const wrapper = mountPicker({ clearable: true, kinds: ['command'] });

    await openList(wrapper);

    const rows = Array.from(document.querySelectorAll<HTMLElement>('[data-slot="command-item"]'));
    const nothing = rows.find((row) => row.textContent!.includes('Nothing'));

    expect(nothing?.querySelector('svg.size-5')).not.toBeNull();
    expect(nothing?.className).toContain('min-h-9');
  });

  it('searches the rows and says when nothing matches', async () => {
    const wrapper = mountPicker({ kinds: ['command', 'pipeline'] });

    await openList(wrapper);

    const input = document.querySelector<HTMLInputElement>('[data-slot="command-input"]')!;

    input.value = 'welc';
    input.dispatchEvent(new Event('input', { bubbles: true }));
    await flushPromises();

    const shown = Array.from(document.querySelectorAll<HTMLElement>('[data-slot="command-item"]'))
      .map((row) => row.textContent!.trim());

    expect(shown).toEqual(['Welcome flow']);

    input.value = 'zzzz';
    input.dispatchEvent(new Event('input', { bubbles: true }));
    await flushPromises();

    expect(document.body.textContent).toContain('Nothing matches that search.');
  });

  it('keeps the list inside a narrow viewport', async () => {
    const wrapper = mountPicker();

    await openList(wrapper);

    const content = document.querySelector<HTMLElement>('[data-slot="popover-content"]')!;

    expect(content.className).toContain('max-w-[calc(100vw-2rem)]');
  });

  it('emits a command target when a command is chosen', async () => {
    const wrapper = mountPicker();

    await openList(wrapper);
    await choose('!so');

    expect(emitted(wrapper)).toEqual({ kind: 'command', id: 'c-2' });
  });

  it('emits a pipeline target when a pipeline is chosen', async () => {
    const wrapper = mountPicker();

    await openList(wrapper);
    await choose('Welcome flow');

    expect(emitted(wrapper)).toEqual({ kind: 'pipeline', id: 'p-1' });
  });

  it('leaves out a kind the surface does not allow', async () => {
    const wrapper: VueWrapper = mountPicker({ kinds: ['pipeline'] });

    await openList(wrapper);

    const labels = Array.from(
      document.querySelectorAll<HTMLElement>('[data-slot="command-group-heading"]'),
    ).map((label) => label.textContent!.trim());

    expect(labels).toEqual(['Pipelines']);
  });

  it('creates a pipeline in place and emits it as the target', async () => {
    created.mockResolvedValue({ id: 'p-new' });
    const wrapper: VueWrapper = mountPicker({ createName: '!hello' });

    await openList(wrapper);
    await choose('Create a new pipeline');

    expect(created).toHaveBeenCalledWith({ name: '!hello' });
    expect(emitted(wrapper)).toEqual({ kind: 'pipeline', id: 'p-new' });
  });

  it('says why a new pipeline was refused and binds nothing', async () => {
    created.mockRejectedValue(new Error('A pipeline with this name already exists.'));
    const wrapper: VueWrapper = mountPicker({ createName: '!hello' });

    await openList(wrapper);
    await choose('Create a new pipeline');

    expect(wrapper.find('[role="alert"]').text()).toBe('A pipeline with this name already exists.');
    expect(wrapper.emitted('update:target')).toBeUndefined();
  });

  it('says it is loading, never the id, until the list with the name is in', async () => {
    pipelineList.data.value = undefined;
    const wrapper: VueWrapper = mountPicker({ target: { kind: 'pipeline', id: 'p-1' } });

    expect(wrapper.find('[role="combobox"]').text()).toBe('Loading…');

    pipelineList.data.value = [welcome];
    await flushPromises();

    expect(wrapper.find('[role="combobox"]').text()).toBe('Welcome flow');
  });

  it('emits null when "nothing" is chosen on a clearable picker', async () => {
    const wrapper: VueWrapper = mountPicker({
      clearable: true,
      target: { kind: 'command', id: 'c-1' },
    });

    await openList(wrapper);
    await choose('Nothing');

    expect(emitted(wrapper)).toBeNull();
  });

  it('shows the refusal the server sent for the target', () => {
    const wrapper: VueWrapper = mountPicker({
      target: { kind: 'command', id: 'c-1' },
      error: 'That command does not exist in this channel.',
    });

    const alert: Element = wrapper.element.querySelector('[role="alert"]')!;

    expect(alert.textContent).toContain('That command does not exist in this channel.');
  });

  it('is one Field block whose error carries the FieldError slot', () => {
    const wrapper: VueWrapper = mountPicker({
      target: { kind: 'command', id: 'c-1' },
      error: 'That command does not exist in this channel.',
    });

    const root: Element = wrapper.element;
    const error: Element = root.querySelector('[data-slot="field-error"]')!;

    expect(root.getAttribute('data-slot')).toBe('field');
    expect(root.hasAttribute('data-target-picker')).toBe(true);
    expect(error.getAttribute('role')).toBe('alert');
    expect(error.textContent).toContain('That command does not exist in this channel.');
  });

  it('names the trigger by its label and marks it invalid on an error', () => {
    const wrapper: VueWrapper = mountPicker({
      label: 'Run this',
      error: 'Pick something.',
    });

    const trigger: Element = wrapper.find('[role="combobox"]').element;

    expect(trigger.getAttribute('aria-label')).toBe('Run this');
    expect(trigger.getAttribute('aria-invalid')).toBe('true');
  });

  it('warns when the bound command is not in this channel', () => {
    const wrapper: VueWrapper = mountPicker({ target: { kind: 'command', id: 'other-tenant' } });

    const alert: Element = wrapper.element.querySelector('[role="alert"]')!;

    expect(alert.textContent).toContain('not in this channel');
  });

  it('offers actions only on a surface that allows them', async () => {
    const wrapper = mountPicker();

    await openList(wrapper);

    expect(document.body.textContent).not.toContain('Play sound');
  });

  it('emits a new action target with empty settings when an action is chosen', async () => {
    const wrapper: VueWrapper = mountPicker({ kinds: ['command', 'action'] });

    await openList(wrapper);

    await vi.waitFor(() => {
      expect(itemWith('Play sound')).toBeDefined();
    });

    await choose('Play sound');

    expect(emitted(wrapper)).toEqual({
      kind: 'action',
      id: '',
      actionType: 'play_sound',
      params: {},
    });
  });

  it('shows the action fields from the catalog and emits the settings typed in them', async () => {
    const wrapper: VueWrapper = mountPicker({
      kinds: ['command', 'action'],
      target: {
        kind: 'action',
        id: '',
        actionType: 'play_sound',
        params: {},
      },
    });

    const input = wrapper.find('[data-action-params] input');

    expect(input.exists()).toBe(true);

    await input.setValue('80');
    await input.trigger('change');
    await input.trigger('keydown', { key: 'Enter' });
    await input.trigger('blur');

    expect(emitted(wrapper)).toEqual({
      kind: 'action',
      id: '',
      actionType: 'play_sound',
      params: { volume: 80 },
    });
  });

  it('shows no settings form for an action without fields', () => {
    const wrapper: VueWrapper = mountPicker({
      kinds: ['action'],
      target: {
        kind: 'action',
        id: '',
        actionType: 'song_skip',
        params: {},
      },
    });

    expect(wrapper.find('[data-action-params]').exists()).toBe(false);
  });

  it('shows a bound action target by its name without a missing warning', () => {
    const wrapper: VueWrapper = mountPicker({
      target: {
        kind: 'action',
        id: '',
        actionType: 'play_sound',
      },
    });

    expect(wrapper.text()).toContain('Play sound');
    expect(wrapper.element.querySelector('[role="alert"]')).toBeNull();
  });

  it('lets a label outside the picker name its button through the trigger id', () => {
    document.body.insertAdjacentHTML('beforeend', '<label for="prize-target">Prize</label>');
    const wrapper: VueWrapper = mountPicker({ triggerId: 'prize-target' });
    const outside: HTMLLabelElement = document.querySelector('label[for="prize-target"]')!;

    expect(outside.control).toBe(wrapper.find('[role="combobox"]').element);
  });

  it('links the open button to the pipeline editor for a pipeline target', () => {
    const wrapper: VueWrapper = mountPicker({ target: { kind: 'pipeline', id: 'p-1' } });

    expect(wrapper.find('a[href="/app/pipelines/p-1"]').exists()).toBe(true);
  });
});
