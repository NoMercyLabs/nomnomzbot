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
import { afterEach, beforeEach, describe, expect, it } from 'vitest';

import type { PipelineActionDescriptor } from '@/api/pipelines';
import { i18n } from '@/i18n';

import StepPalette from '../components/StepPalette.vue';

const action = (type: string, category: string): PipelineActionDescriptor => ({
  type,
  category: { key: category },
  description: { key: `${type}.description` },
  fields: [],
});

let mounted: VueWrapper | null = null;

beforeEach(() => {
  localStorage.clear();
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function open(): Promise<VueWrapper> {
  mounted = mount(StepPalette, {
    props: {
      actions: [
        action('b_step', 'chat'),
        action('a_step', 'chat'),
        action('c_step', 'chat'),
      ],
      readOnly: false,
      target: null,
    },
    global: { plugins: [i18n] },
    attachTo: document.body,
  });

  await flushPromises();

  return mounted;
}

const types = (wrapper: VueWrapper): string[] =>
  wrapper.findAll('[data-palette-action]').map((row) =>
    row.attributes('data-palette-action') ?? '');

describe('StepPalette sort', () => {
  it('opens A to Z and the flip button reverses the steps', async () => {
    const wrapper = await open();

    expect(types(wrapper)).toEqual(['a_step', 'b_step', 'c_step']);

    await wrapper.get('[data-list-sort-flip]').trigger('click');

    expect(types(wrapper)).toEqual(['c_step', 'b_step', 'a_step']);
  });
});
