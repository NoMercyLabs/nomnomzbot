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
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { computed, ref } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import type { NewAsset } from '@/api/assets';
import type { PickerKind } from '@/api/pipelines';
import { i18n } from '@/i18n';

import StepPicker from '../components/StepPicker.vue';

const uploads = vi.hoisted(() => ({
  sent: [] as unknown[],
  fails: false,
}));

vi.mock('@/api/assets', () => ({
  useUploadAsset: () => ({
    isPending: ref(false),
    mutateAsync: async (asset: NewAsset) => {
      if (uploads.fails)
        throw new Error('Asset exceeds the 25 MB size limit.');

      uploads.sent.push(asset);

      return { id: '01JEXAMPLEVIDEO0000000000A' };
    },
  }),
}));

vi.mock('@/api/pipelines', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/api/pipelines')>()),
  usePipelineOptions: () => ({
    data: computed(() =>
      ({
        sourceAvailable: true,
        items: [],
        totalCount: 0,
      })),
    isPending: ref(false),
    isFetching: ref(false),
    refetch: vi.fn<() => Promise<void>>(),
  }),
  usePipelineOption: () => ({ data: computed(() =>
    null) }),
}));

const held = vi.hoisted(() => ({ keys: [] as string[] }));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => held.keys.includes(key),
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  uploads.sent = [];
  uploads.fails = false;
  held.keys = ['sounds:write'];
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function picker(kind: PickerKind): Promise<VueWrapper> {
  const blank = { template: '<div />' };
  const router = createRouter({ history: createMemoryHistory(), routes: [{ path: '/', component: blank }] });

  await router.push('/');

  mounted = mount(StepPicker, {
    attachTo: document.body,
    props: {
      id: 'f',
      kind,
      value: '',
      required: false,
    },
    global: { plugins: [i18n, router] },
  });

  return mounted;
}

async function chooseFile(wrapper: VueWrapper): Promise<void> {
  const input = wrapper.find<HTMLInputElement>('input[type="file"]');

  Object.defineProperty(input.element, 'files', {
    value: [new File(['x'], 'jim.mp4', { type: 'video/mp4' })],
    configurable: true,
  });

  await input.trigger('change');
  await flushPromises();
}

describe('uploading a file from the asset picker', () => {
  it('saves the video and sets the step to the new file', async () => {
    const wrapper = await picker('asset');

    expect(wrapper.find('input[type="file"]').attributes('accept')).toBe('image/*,video/mp4,video/webm');

    await chooseFile(wrapper);

    expect(uploads.sent).toHaveLength(1);
    expect(uploads.sent[0]).toMatchObject({ displayName: 'jim' });
    expect(wrapper.emitted('change')).toEqual([['01JEXAMPLEVIDEO0000000000A']]);
  });

  it('shows why an upload failed and leaves the step as it was', async () => {
    uploads.fails = true;
    const wrapper = await picker('asset');

    await chooseFile(wrapper);

    expect(wrapper.text()).toContain('Asset exceeds the 25 MB size limit.');
    expect(wrapper.emitted('change')).toBeUndefined();
  });

  it('offers no upload to someone who may not add files', async () => {
    held.keys = [];
    const wrapper = await picker('asset');

    expect(wrapper.find('input[type="file"]').exists()).toBe(false);
  });

  it('offers no upload on other lists', async () => {
    const wrapper = await picker('reward');

    expect(wrapper.find('input[type="file"]').exists()).toBe(false);
  });
});
