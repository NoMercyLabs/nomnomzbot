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
import { describe, expect, it } from 'vitest';

import ListDetail from '@/components/layout/ListDetail.vue';

const list = '<div>list</div>';
const detail = '<div>detail</div>';

describe('the list and detail layout', () => {
  it('gives the list the full width until a row is open, then puts the detail beside it', async () => {
    const wrapper = mount(ListDetail, { slots: { list, detail } });
    const columns = (): string =>
      wrapper.get('[data-slot="list-detail"]').classes().join(' ');

    expect(wrapper.find('[data-slot="list-detail-detail"]').exists()).toBe(false);
    expect(columns()).not.toContain('grid-cols');

    await wrapper.setProps({ showDetail: true });

    expect(wrapper.get('[data-slot="list-detail-detail"]').text()).toBe('detail');
    expect(columns()).toContain('md:grid-cols');
  });

  it('keeps the list in view when a row is open but the person gets no detail', () => {
    const wrapper = mount(ListDetail, { props: { showDetail: true }, slots: { list } });

    expect(wrapper.find('[data-slot="list-detail-detail"]').exists()).toBe(false);
    expect(wrapper.get('[data-slot="list-detail-list"]').classes()).not.toContain('max-md:hidden');
  });
});
