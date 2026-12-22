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

import { mount } from '@vue/test-utils';
import { beforeEach, describe, expect, it } from 'vitest';

import { i18n } from '@/i18n';

import en from '../i18n/en.json';
import InsertPoint from '../components/InsertPoint.vue';

beforeEach(() => {
  i18n.global.mergeLocaleMessage('en', en);
});

describe('InsertPoint', () => {
  it('names the step it adds before and asks for an insert on a click', async () => {
    const wrapper = mount(InsertPoint, {
      props: { number: '2' },
      global: { plugins: [i18n] },
    });

    const button = wrapper.get('button');

    expect(button.attributes('aria-label')).toBe('Add a step before step 2');

    await button.trigger('click');

    expect(wrapper.emitted('insert')).toEqual([[]]);
  });

  // A drag counts only the cards of a lane, so the plus never shifts where a dropped step lands.
  it('is no card, so a drag skips it', () => {
    const wrapper = mount(InsertPoint, {
      props: { number: '1' },
      global: { plugins: [i18n] },
    });

    expect(wrapper.element.tagName).toBe('LI');
    expect(wrapper.element.hasAttribute('data-step')).toBe(false);
    expect(wrapper.element.hasAttribute('data-insert-point')).toBe(true);
  });
});
