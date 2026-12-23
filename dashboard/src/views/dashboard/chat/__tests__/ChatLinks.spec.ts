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

// Stoney 2026-12-22: "urls are not clickable, do not show a preview or any og data and are not openable
// in my browser". A web address in a chat line is a real link, with the preview the server fetched.
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { computed } from 'vue';

import type { ChatLine as ChatLineData } from '@/api/chat';
import { i18n } from '@/i18n';

import { chatDisplayDefaults, type ChatDisplay } from '../chatDisplay';
import ChatLine from '../components/ChatLine.vue';
import en from '../i18n/en.json';

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: { value: true }, can: (): boolean => false }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: computed(() => 'c1'), current: computed(() => null) }),
}));

type Fragment = ChatLineData['fragments'][number];

const address = 'https://github.com/NoMercy-Entertainment/nomercy-ffmpeg';

function text(value: string): Fragment {
  return {
    type: 'text',
    text: value,
    emote: null,
    cheermote: null,
    mention: null,
    linkPreview: null,
  };
}

// A link fragment as the server sends it, live and from the stored history alike.
const previewed: Fragment = {
  type: 'link',
  text: address,
  emote: null,
  cheermote: null,
  mention: null,
  linkUrl: address,
  linkPreview: {
    host: 'github.com',
    title: 'nomercy-ffmpeg',
    description: 'FFmpeg builds for NoMercy',
    imageUrl: 'https://opengraph.githubassets.com/1/nomercy-ffmpeg',
  },
};

const baseLine: ChatLineData = {
  id: 'm1',
  channelId: 'c1',
  userId: 'u1',
  displayName: 'Mahybe',
  username: 'mahybe',
  message: '',
  fragments: [],
  userType: 'vip',
  isSubscriber: false,
  isVip: true,
  isArtist: false,
  isModerator: false,
  isBroadcaster: false,
  isCheer: false,
  isCommand: false,
  badges: [],
  bitsAmount: 0,
  color: null,
  messageType: 'text',
  timestamp: '2026-12-22T14:42:46Z',
  provider: 'twitch',
};

let mounted: VueWrapper | null = null;

beforeEach(() => {
  setActivePinia(createPinia());
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  vi.restoreAllMocks();
});

async function show(
  fragments: Fragment[],
  options: { display?: Partial<ChatDisplay>; removed?: ChatLineData['removed'] } = {},
): Promise<VueWrapper> {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  mounted = mount(ChatLine, {
    props: {
      line: {
        ...baseLine,
        fragments,
        removed: options.removed,
      },
      channelId: 'c1',
      display: {
        ...chatDisplayDefaults,
        ...options.display,
      },
      index: 0,
      me: null,
    },
    attachTo: document.body,
    global: { plugins: [i18n, createPinia(), [VueQueryPlugin, { queryClient: queries }]] },
  });

  await flushPromises();

  return mounted;
}

async function openDetails(wrapper: VueWrapper): Promise<HTMLElement> {
  await wrapper.find('[data-link-preview]').trigger('click');
  await flushPromises();

  const details = document.querySelector<HTMLElement>('[data-link-details]');

  if (!details)
    throw new Error('the link popup did not open');

  return details;
}

describe('a web address in a chat line', () => {
  it('draws an https address as a link to that address that opens in a new tab', async () => {
    const wrapper = await show([text(`look at ${address} please`)]);
    const link = wrapper.find('[data-chat-link]');

    expect(link.element.tagName).toBe('A');
    expect(link.attributes('href')).toBe(address);
    expect(link.attributes('target')).toBe('_blank');
    expect(link.attributes('rel')).toBe('noopener noreferrer nofollow');
    expect(link.text()).toBe(address);
    expect(link.attributes('title')).toContain('github.com');
  });

  it('keeps the words around the address as they were typed', async () => {
    const wrapper = await show([text(`look at ${address}, please`)]);

    expect(wrapper.find('p').text()).toContain(`look at ${address}, please`);
  });

  it('leaves a javascript: or ftp: address as text', async () => {
    const wrapper = await show([text('javascript:alert(1) ftp://files.example/x')]);

    expect(wrapper.findAll('a')).toHaveLength(0);
    expect(wrapper.find('p').text()).toContain('javascript:alert(1) ftp://files.example/x');
  });

  it('a click on the link does not pick the chatter', async () => {
    const wrapper = await show([text(address)]);

    await wrapper.find('[data-chat-link]').trigger('click');

    expect(wrapper.emitted('focus')).toBeUndefined();
  });

  it('a click on the words beside the link still picks the chatter', async () => {
    const wrapper = await show([text(`see ${address}`)]);

    await wrapper.find('p').trigger('click');

    expect(wrapper.emitted('focus')).toHaveLength(1);
  });

  it('with links off, the address is plain text again', async () => {
    const wrapper = await show([text(address)], { display: { links: false } });

    expect(wrapper.findAll('a')).toHaveLength(0);
    expect(wrapper.find('p').text()).toContain(address);
  });
});

describe('the preview card of a link', () => {
  // Stoney 2026-12-23: "it should be a small thumbnail and get a popup with info and a button to open in a new
  // tab or window. You can display the full info in there instead, keep it neat for inline chat".
  it('is one button with the thumbnail, title and site, and leaves the description out', async () => {
    const wrapper = await show([text('new build '), previewed]);
    const card = wrapper.find('[data-link-preview]');

    expect(card.element.tagName).toBe('BUTTON');
    expect(card.text()).toContain('github.com');
    expect(card.find('[data-link-preview-title]').text()).toBe('nomercy-ffmpeg');
    expect(card.text()).not.toContain('FFmpeg builds for NoMercy');

    expect(card.find('[data-link-preview-image]').attributes('src')).toBe(
      'https://opengraph.githubassets.com/1/nomercy-ffmpeg',
    );

    expect(card.find('[data-link-preview-image]').attributes('loading')).toBe('lazy');
    expect(document.querySelector('[data-link-details]')).toBeNull();
  });

  it('opens a popup with everything the server read, and does not pick the chatter', async () => {
    const wrapper = await show([previewed]);
    const details = await openDetails(wrapper);

    expect(details.textContent).toContain('github.com');
    expect(details.textContent).toContain('nomercy-ffmpeg');
    expect(details.textContent).toContain('FFmpeg builds for NoMercy');

    expect(details.querySelector('[data-link-details-image]')?.getAttribute('src')).toBe(
      'https://opengraph.githubassets.com/1/nomercy-ffmpeg',
    );

    expect(wrapper.emitted('focus')).toBeUndefined();
  });

  it('opens the page in a new tab from the popup', async () => {
    const details = await openDetails(await show([previewed]));
    const tab = details.querySelector('[data-link-open-tab]');

    expect(tab?.tagName).toBe('A');
    expect(tab?.getAttribute('href')).toBe(address);
    expect(tab?.getAttribute('target')).toBe('_blank');
    expect(tab?.getAttribute('rel')).toBe('noopener noreferrer nofollow');
  });

  it('opens the page in a window of its own that cannot reach the dashboard', async () => {
    const open = vi.spyOn(window, 'open').mockReturnValue(null);
    const details = await openDetails(await show([previewed]));

    details.querySelector<HTMLElement>('[data-link-open-window]')?.click();

    expect(open).toHaveBeenCalledTimes(1);

    const [opened, target, features] = open.mock.calls[0]!;

    expect(opened).toBe(address);
    expect(target).toBe('_blank');
    expect(features?.split(',')).toEqual(expect.arrayContaining(['popup', 'noopener', 'noreferrer']));
  });

  it('with preview pictures off, the popup loads no picture either', async () => {
    const wrapper = await show([previewed], { display: { previewImages: false } });
    const details = await openDetails(wrapper);

    expect(details.textContent).toContain('FFmpeg builds for NoMercy');
    expect(details.querySelector('img')).toBeNull();
  });

  it('shows one card for an address shared twice', async () => {
    const wrapper = await show([previewed, text(' and again '), previewed]);

    expect(wrapper.findAll('[data-link-preview]')).toHaveLength(1);
  });

  it('with previews off, shows no card but keeps the link', async () => {
    const wrapper = await show([previewed], { display: { linkPreviews: false } });

    expect(wrapper.findAll('[data-link-preview]')).toHaveLength(0);
    expect(wrapper.find('[data-chat-link]').attributes('href')).toBe(address);
  });

  it('with preview pictures off, keeps the card without its picture', async () => {
    const wrapper = await show([previewed], { display: { previewImages: false } });

    expect(wrapper.find('[data-link-preview-title]').text()).toBe('nomercy-ffmpeg');
    expect(wrapper.findAll('[data-link-preview-image]')).toHaveLength(0);
  });

  it('hides a picture that fails to load and keeps the card', async () => {
    const wrapper = await show([previewed]);

    await wrapper.find('[data-link-preview-image]').trigger('error');

    expect(wrapper.findAll('[data-link-preview-image]')).toHaveLength(0);
    expect(wrapper.find('[data-link-preview-title]').text()).toBe('nomercy-ffmpeg');
  });

  it('never loads a picture from a non-web address', async () => {
    const wrapper = await show([
      {
        ...previewed,
        linkPreview: {
          host: 'github.com',
          title: 'x',
          imageUrl: 'javascript:alert(1)',
        },
      },
    ]);

    expect(wrapper.findAll('[data-link-preview-image]')).toHaveLength(0);
  });
});

describe('a removed message', () => {
  it('shows no link and no preview card', async () => {
    const wrapper = await show([text('see '), previewed], { removed: 'deleted' });

    expect(wrapper.findAll('a')).toHaveLength(0);
    expect(wrapper.findAll('[data-link-preview]')).toHaveLength(0);
  });
});

describe('a link in an OBS dock', () => {
  it('offers a copy of the address, since OBS opens new tabs in its own window', async () => {
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(
      'Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/127.0.0.0 Safari/537.36 OBS/32.0.2',
    );

    const wrapper = await show([text(address)]);

    expect(wrapper.find('[data-copy-link]').attributes('aria-label')).toBe('Copy link');
  });

  it('shows no copy button in a normal browser', async () => {
    const wrapper = await show([text(address)]);

    expect(wrapper.findAll('[data-copy-link]')).toHaveLength(0);
  });
});
