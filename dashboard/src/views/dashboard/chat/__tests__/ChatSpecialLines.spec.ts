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

// A special line is a normal message with a header above it and a highlight behind it (Stoney 2026-12-22:
// "this should just be a normal message with the added header and highlight").
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { mount, type VueWrapper } from '@vue/test-utils';
import { createPinia } from 'pinia';
import { describe, expect, it } from 'vitest';
import { defineComponent, h } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import type { ChatLine as Line } from '@/api/chat';
import type { ReviewQueueItem } from '@/api/home';
import { TooltipProvider } from '@/components/ui/tooltip';
import { i18n } from '@/i18n';
import appWords from '@/i18n/locales/en.json';
import { rewardLine } from '@/realtime/redemptionLines';

import { chatDisplayDefaults, type ChatDisplay } from '../chatDisplay';
import AttentionLine from '../components/AttentionLine.vue';
import ChatLine from '../components/ChatLine.vue';
import ChatNativeLine from '../components/ChatNativeLine.vue';
import RedemptionLine from '../components/RedemptionLine.vue';
import en from '../i18n/en.json';
import { announcementTones, lineOutline, lineRadius, lineToneWash } from '../lineTone';

i18n.global.mergeLocaleMessage('en', appWords);
i18n.global.mergeLocaleMessage('en', en);

const display = {
  ...chatDisplayDefaults,
  avatars: true,
  pronouns: true,
} as const satisfies ChatDisplay;

function inTooltips(component: object, props: Record<string, unknown>): VueWrapper {
  const host = defineComponent(() =>
    () =>
      h(TooltipProvider, null, () =>
        h(component, props)));

  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/', component: { render: () => null } }],
  });

  const query: [typeof VueQueryPlugin, { queryClient: QueryClient }] = [
    VueQueryPlugin,
    { queryClient: new QueryClient() },
  ];

  return mount(host, { global: { plugins: [i18n, createPinia(), router, query] } });
}

const message = {
  id: 'm1',
  channelId: 'c1',
  userId: 'u1',
  displayName: 'Stoney_Eagle',
  username: 'stoney_eagle',
  message: 'Go give them a follow!',
  fragments: [],
  badges: [],
  color: null,
  pronouns: 'he/him',
  timestamp: '2026-11-04T12:00:00Z',
  provider: 'twitch',
} as unknown as Line;

const announcement = {
  ...message,
  id: 'a1',
  kind: 'notice',
  noticeType: 'announcement',
  announcementColor: 'PRIMARY',
} as unknown as Line;

const sub = {
  ...message,
  id: 's1',
  kind: 'notice',
  noticeType: 'sub',
  systemText: 'Stoney_Eagle subscribed',
  message: '',
} as unknown as Line;

const held: ReviewQueueItem = {
  id: 'q1',
  source: 'automod',
  status: 'pending',
  targetTwitchUserId: '9001',
  targetUsernameSnapshot: 'MrDeamonWolf',
  messageContentSnapshot: 'held for a good reason',
  autoModCategory: 'aggression',
  createdAt: '2026-10-12T18:10:30Z',
  resolvedAt: null,
  resolvedByName: null,
  resolutionAction: null,
};

const redemption = rewardLine({
  broadcasterId: 'c1',
  redemptionId: 'r0',
  rewardId: 'rw',
  rewardTitle: 'Hydrate',
  userId: 'u1',
  userDisplayName: 'Viewer',
  userInput: 'drink water',
  cost: 500,
  timestamp: '2026-10-15T20:00:00Z',
} as Parameters<typeof rewardLine>[0]);

const kinds = [
  ['an announcement', ChatNativeLine, { line: announcement, display }],
  ['a notice', ChatNativeLine, { line: sub, display }],
  ['a redemption', RedemptionLine, { line: redemption, display }],
  ['an attention item', AttentionLine, {
    item: held,
    display,
    canResolve: true,
  }],
] as const satisfies readonly (readonly [string, object, Record<string, unknown>])[];

const normal = inTooltips(ChatLine, {
  line: message,
  channelId: 'c1',
  display,
  index: 0,
  me: null,
}).find('[data-line-id="m1"]');

describe('every special line is the shared line frame', () => {
  it.each(kinds)('%s is drawn by the frame', (_name, component, props) => {
    const wrapper = inTooltips(component, props);

    expect(wrapper.find('[data-line-frame]').exists()).toBe(true);
  });

  it.each(kinds)('%s starts with the time and the picture place of a message', (_name, component, props) => {
    const frame = inTooltips(component, props).find('[data-line-frame]');
    const special = Array.from(frame.element.children, (child) => child.tagName);
    const regular = Array.from(normal.element.children, (child) => child.tagName);

    expect(special.slice(0, 2)).toEqual(regular.slice(0, 2));
  });

  it.each(kinds)('%s keeps the padding of a message', (_name, component, props) => {
    const frame = inTooltips(component, props).find('[data-line-frame]');

    expect(frame.classes()).toEqual(expect.arrayContaining(['px-3', 'py-2']));
  });

  it.each(kinds)('%s rounds its highlight concentric to the feed frame', (_name, component, props) => {
    const frame = inTooltips(component, props).find('[data-line-frame]');

    expect(frame.classes()).toContain(lineRadius);
  });

  it.each(kinds)('%s keeps a small gap to the line above and below', (_name, component, props) => {
    const frame = inTooltips(component, props).find('[data-line-frame]');

    expect(frame.element.parentElement?.classList.contains('py-0.5')).toBe(true);
  });

  it.each(kinds)('%s has no stripe on one side', (_name, component, props) => {
    const frame = inTooltips(component, props).find('[data-line-frame]');

    expect(frame.classes().filter((name) => name.startsWith('border'))).toEqual([]);
  });
});

describe('an announcement is a message with a header', () => {
  it('says Announcement once, in the header, and no "by" line', () => {
    const header = inTooltips(ChatNativeLine, { line: announcement, display })
      .find('[data-line-header]');

    expect(header.text()).toContain('Announcement');
    expect(header.text()).not.toContain('by Stoney_Eagle');
  });

  it('puts the chatter name and pronouns where a message has them, not in the header', () => {
    const wrapper = inTooltips(ChatNativeLine, { line: announcement, display });
    const head = wrapper.find('[data-line-head]');

    expect(head.text()).toBe('Stoney_Eaglehe/him');
  });

  it('draws the chatter name in the chat color the chatter picked', () => {
    const wrapper = inTooltips(ChatNativeLine, {
      line: { ...announcement, color: '#ff4d6a' },
      display,
    });

    expect(wrapper.find('[data-line-head] [data-user]').attributes('style')).toContain('color');
  });

  it('starts the text right after the name row, with no extra space like a message', () => {
    const wrapper = inTooltips(ChatNativeLine, { line: announcement, display });
    const after = wrapper.find('[data-line-head]').element.nextSibling;

    expect(after?.textContent).toBe('Go give them a follow!');
  });

  it('keeps the announcement text in the line, after the name', () => {
    const wrapper = inTooltips(ChatNativeLine, { line: announcement, display });
    const body = wrapper.find('[data-line-head]').element.parentElement;

    expect(body?.textContent).toContain('Go give them a follow!');
  });

  it.each(Object.entries(announcementTones))('tells color %s apart by its tint', (color, tone) => {
    const wrapper = inTooltips(ChatNativeLine, {
      line: { ...announcement, announcementColor: color },
      display,
    });
    const frame = wrapper.find('[data-line-frame]');

    expect(frame.classes()).toContain(lineToneWash[tone]);
  });

  it('marks the color on the line for the specs and the stream tools that read it', () => {
    const wrapper = inTooltips(ChatNativeLine, {
      line: { ...announcement, announcementColor: 'GREEN' },
      display,
    });

    expect(wrapper.find('[data-announcement-color="GREEN"]').exists()).toBe(true);
  });
});

describe('a normal line draws its hint like a special line header', () => {
  it('shows the first-message hint in the shared header', () => {
    const first = {
      ...message,
      hints: {
        firstEver: true,
        firstOfDay: true,
        firstOfStream: true,
        accountCreatedAt: null,
      },
    } as unknown as Line;
    const wrapper = inTooltips(ChatLine, {
      line: first,
      channelId: 'c1',
      display,
      index: 0,
      me: null,
    });

    expect(wrapper.find('[data-hints]').attributes('data-line-header')).toBeDefined();
  });

  it('gives a Highlight My Message line its own outline, not the tint of an announcement', () => {
    const highlighted = { ...message, messageType: 'channel_points_highlighted' } as unknown as Line;
    const row = inTooltips(ChatLine, {
      line: highlighted,
      channelId: 'c1',
      display,
      index: 0,
      me: null,
    }).find('[data-line-id="m1"]');

    const outline = lineOutline.split(' ');

    expect(row.classes()).toEqual(expect.arrayContaining(outline));
  });

  it('does not tint a Highlight My Message line like the primary announcement', () => {
    const highlighted = { ...message, messageType: 'channel_points_highlighted' } as unknown as Line;
    const row = inTooltips(ChatLine, {
      line: highlighted,
      channelId: 'c1',
      display,
      index: 0,
      me: null,
    }).find('[data-line-id="m1"]');

    expect(row.classes()).not.toContain(lineToneWash.primary);
  });

  it('rounds a message row concentric to the feed frame', () => {
    expect(normal.classes()).toContain(lineRadius);
  });
});
