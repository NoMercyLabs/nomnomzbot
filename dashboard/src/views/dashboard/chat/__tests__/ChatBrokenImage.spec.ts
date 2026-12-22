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

// Stoney 2026-12-22: a chatter's GIF showed as the browser's broken-image icon. An image in a chat line that
// fails to load is gone, and its address is a link in its place.
import { mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, describe, expect, it } from 'vitest';

import type { ChatLine } from '@/api/chat';
import { i18n } from '@/i18n';

import { chatDisplayDefaults } from '../chatDisplay';
import ChatFragments from '../components/ChatFragments.vue';

const gif = 'https://media.tenor.com/abc123/linus-snoppy.gif';
const other = 'https://media.giphy.com/media/l0HlBO7eyXzSZkJri/giphy.gif';

let mounted: VueWrapper | null = null;

afterEach(() => {
  mounted?.unmount();
  mounted = null;
});

function htmlFragment(html: string): ChatLine['fragments'][number] {
  return {
    type: 'html',
    text: html,
    emote: null,
    cheermote: null,
    mention: null,
    linkUrl: null,
    linkPreview: null,
    gif: null,
  };
}

function show(html: string): VueWrapper {
  mounted = mount(ChatFragments, {
    props: {
      fragments: [htmlFragment(html)],
      display: chatDisplayDefaults,
      me: null,
    },
    attachTo: document.body,
    global: { plugins: [i18n] },
  });

  return mounted;
}

describe('an image in a chat line that fails to load', () => {
  it('is removed and its address is a link that opens in a new tab', async () => {
    const wrapper = show(`<img src="${gif}" />`);

    await wrapper.find('img').trigger('error');

    const link = wrapper.find('[data-chat-link]');

    expect(wrapper.find('img').exists()).toBe(false);
    expect(link.attributes('href')).toBe(gif);
    expect(link.attributes('target')).toBe('_blank');
  });

  it('leaves an image that loads in place and shows no link', () => {
    const wrapper = show(`<img src="${gif}" />`);

    expect(wrapper.find('img').attributes('src')).toBe(gif);
    expect(wrapper.find('[data-chat-link]').exists()).toBe(false);
  });

  it('turns only the image that failed into a link', async () => {
    const wrapper = show(`<img src="${gif}" /><img src="${other}" />`);

    await wrapper.findAll('img')[0]?.trigger('error');

    expect(wrapper.find('img').attributes('src')).toBe(other);
    expect(wrapper.find('[data-chat-link]').attributes('href')).toBe(gif);
  });
});
