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
import { flushPromises, mount } from '@vue/test-utils';
import { describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';

import { i18n } from '@/i18n';

import ObsStreamWarning from '../components/ObsStreamWarning.vue';

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    POST: async () => ({ data: { data: 'OnStream' }, response: { status: 200, ok: true } }),
    GET: async () => ({ data: { data: 'PreviewOnly' }, response: { status: 200, ok: true } }),
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

// The warning shows on the Overlays page, which never loads the OBS page's words. The component loads them itself.
describe('ObsStreamWarning on a page that did not load the OBS words', () => {
  it('shows the English words, not the raw keys', async () => {
    const wrapper = mount(ObsStreamWarning, {
      attachTo: document.body,
      props: { sourceName: 'NomNomzBot - Overlays', state: 'PreviewOnly' },
      global: { plugins: [i18n, [VueQueryPlugin, { queryClient: new QueryClient() }]] },
    });

    await flushPromises();

    await vi.waitFor(() => {
      expect(wrapper.text()).toContain('Added, but not on stream yet. Run the Studio Mode transition.');
    });

    expect(wrapper.text()).toContain('Send to stream');
    expect(wrapper.text()).not.toContain('dashboard.obs.streamWarning');
    expect(wrapper.find('[data-obs-stream-warning]').classes()).not.toContain('invisible');

    wrapper.unmount();
  });
});
