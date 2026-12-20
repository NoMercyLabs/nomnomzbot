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
import { describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';

import { i18n } from '@/i18n';

import ActAsExit from '../ActAsExit.vue';

vi.mock('@/api/auth', () => ({
  useCurrentUser: () => ({ data: ref({ displayName: 'Anda' }) }),
}));

vi.mock('@/composables/useActAs', () => ({
  useActAsExit: () => ({
    acting: ref(true),
    exit: vi.fn<() => Promise<void>>(),
    returnToAdmin: vi.fn<() => Promise<void>>(),
  }),
}));

describe('the Acting as banner', () => {
  it('wears the warning color, so an admin never mistakes it for a normal page part', () => {
    const banner = mount(ActAsExit, { global: { plugins: [i18n] } });
    const root = banner.get('[data-slot="act-as-bar"]');

    expect(root.classes()).toContain('bg-warning/15');
    expect(root.classes()).not.toContain('bg-muted');
    expect(root.text()).toContain('Anda');
  });
});
