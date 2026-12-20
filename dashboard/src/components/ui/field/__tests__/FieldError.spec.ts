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

import FieldError from '@/components/ui/field/FieldError.vue';

describe('FieldError', () => {
  it('leads the message with an icon so color is not the only cue', () => {
    const wrapper = mount(FieldError, { props: { errors: ['Name is required'] } });

    expect(wrapper.attributes('role')).toBe('alert');
    expect(wrapper.find('svg[data-field-error-icon]').exists()).toBe(true);
    expect(wrapper.text()).toContain('Name is required');
  });

  it('renders nothing when there is no error', () => {
    const wrapper = mount(FieldError, { props: { errors: [] } });

    expect(wrapper.find('svg').exists()).toBe(false);
    expect(wrapper.find('[data-slot="field-error"]').exists()).toBe(false);
  });
});
