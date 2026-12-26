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

// Stoney 2026-12-22: "i want all events to stand out from a normal chat message". A cheer is still a chat
// message from a person, so it keeps the line actions of a message and gains the event's header and tint.
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createPinia } from 'pinia';
import { describe, expect, it, vi } from 'vitest';
import { defineComponent, h } from 'vue';

import type { ChatLine as ChatLineData } from '@/api/chat';
import { TooltipProvider } from '@/components/ui/tooltip';
import { i18n } from '@/i18n';
import appWords from '@/i18n/locales/en.json';
import { eventBaseLine } from '@/realtime/redemptionLines';

import { chatDisplayDefaults } from '../chatDisplay';
import { chatEventOf } from '../chatEvents';
import ChatLine from '../components/ChatLine.vue';
import en from '../i18n/en.json';
import { lineToneLoud, lineToneWash } from '../lineTone';

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: { value: true }, can: (): boolean => true }),
}));

i18n.global.mergeLocaleMessage('en', appWords);
i18n.global.mergeLocaleMessage('en', en);

const cheerOf = (bits: number): ChatLineData => ({
  ...eventBaseLine(`cheer-${bits}`, {
    userId: 'u1',
    displayName: 'Supporter',
    username: 'supporter',
    channelId: 'c1',
    timestamp: '2026-12-22T20:00:00Z',
    message: `Cheer${bits} go go`,
    color: null,
  }),
  kind: 'message',
  isCheer: true,
  bitsAmount: bits,
  fragments: [
    {
      type: 'text',
      text: `Cheer${bits} go go`,
      emote: null,
      cheermote: null,
      mention: null,
      linkPreview: null,
    },
  ],
});

function mounted(line: ChatLineData): VueWrapper {
  const event = chatEventOf(line);
  const queries = new QueryClient();
  const host = defineComponent({
    render: () =>
      h(TooltipProvider, null, () =>
        h(ChatLine, {
          line,
          event,
          channelId: 'c1',
          display: chatDisplayDefaults,
          index: 0,
          me: null,
          channelPlatform: 'twitch',
        })),
  });

  return mount(host, {
    global: { plugins: [i18n, createPinia(), [VueQueryPlugin, { queryClient: queries }]] },
  });
}

describe('a cheer drawn as an event on a chat line', () => {
  it('names the event and sets the Bits apart above the message', async () => {
    const wrapper = mounted(cheerOf(500));

    await flushPromises();

    expect(wrapper.get('[data-line-id="cheer-500"]').attributes('data-event-kind')).toBe('cheer');
    expect(wrapper.get('[data-event-header]').text()).toContain('Cheer');
    expect(wrapper.get('[data-event-amount]').text()).toBe('500 Bits');
  });

  it('keeps the chatter\'s words and the line actions of a message', async () => {
    const wrapper = mounted(cheerOf(500));

    await flushPromises();

    const actions = wrapper.findAll('[data-line-action]').map((action) =>
      action.attributes('data-line-action'));

    expect(wrapper.get('[data-line-id="cheer-500"]').text()).toContain('Cheer500 go go');
    expect(actions).toEqual(expect.arrayContaining(['reply', 'timeout', 'delete', 'ban']));
  });

  it('takes the clear tint under 1000 Bits and the loud tint from 1000', async () => {
    const clear = mounted(cheerOf(500));
    const loud = mounted(cheerOf(1000));

    await flushPromises();

    expect(clear.get('[data-line-id="cheer-500"]').attributes('data-event-level')).toBe('clear');
    expect(clear.get('[data-line-id="cheer-500"]').classes()).toContain(lineToneWash.info);
    expect(loud.get('[data-line-id="cheer-1000"]').attributes('data-event-level')).toBe('loud');
    expect(loud.get('[data-line-id="cheer-1000"]').classes()).toContain('ring-1');
    expect(lineToneLoud.info).toContain('ring-1');
  });

  it('a normal message has no event header', async () => {
    const wrapper = mounted({
      ...cheerOf(0),
      isCheer: false,
      bitsAmount: 0,
    });

    await flushPromises();

    expect(wrapper.find('[data-event-header]').exists()).toBe(false);
  });
});
