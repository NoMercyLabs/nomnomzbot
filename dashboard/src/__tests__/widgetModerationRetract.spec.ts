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

import { mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { widgetSettingsHost } from '@/lib/widgetSettingsHost';

import Alerts from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/alerts.vue';
import ChatBox from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/chat_box.vue';
import ChatOverlay from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Bundles/chat_overlay/index.vue';
import EmoteWall from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/emote_wall.vue';
import EventTicker from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/event_ticker.vue';
import MediaPop from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/media_pop.vue';
import RecentFollowers from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/recent_followers.vue';
import RedemptionAlert from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/redemption_alert.vue';
import Stage from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/stage.vue';
import TtsCaption from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/tts_caption.vue';

// Moderation removes a viewer (ban, timeout, nuke) or one message. The bot pushes a "retract" widget event
// with the platform author id and, for one message, its id. Both chat widgets and the alerts widget must drop what
// they hold from that source. The widgets are overlay SFCs served by the bot; this stub is the host SDK.
type Handler = (data: unknown, type: string, meta?: { occurredAt: string }) => void;

const handlers: Record<string, Handler> = {};

const sdk = {
  onSettings: () => sdk,
  on: (type: string, cb: Handler) => {
    handlers[type] = cb;

    return sdk;
  },
  off: (type: string) => {
    delete handlers[type];

    return sdk;
  },
  image: (url: string) => url,
};

const wrappers: VueWrapper[] = [];

function chatLine(id: string, userId: string, message: string): Record<string, unknown> {
  return {
    id,
    channelId: 'channel-1',
    userId,
    displayName: userId,
    username: userId,
    message,
    fragments: [{ type: 'text', text: message }],
    userType: 'viewer',
    isCommand: false,
    badges: [],
    bitsAmount: 0,
    messageType: 'chat',
    timestamp: '2026-10-28T12:00:00.0000000Z',
    provider: 'twitch',
  };
}

function follow(userId: string, displayName: string): void {
  handlers.follow!({ userId, displayName }, 'follow');
}

async function settle(): Promise<void> {
  await vi.advanceTimersByTimeAsync(50);
}

beforeEach(() => {
  const host = widgetSettingsHost();

  vi.useFakeTimers();
  vi.stubGlobal('NomNomz', { ...sdk, ...host });
});

afterEach(() => {
  wrappers.splice(0).forEach((w) => w.unmount());
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe.each([
  {
    name: 'the chat box',
    widget: ChatBox,
    row: '.line',
  },
  {
    name: 'the chat overlay',
    widget: ChatOverlay,
    row: '.message-container',
  },
])('$name drops what a moderation retract names', ({ widget, row }) => {
  it('removes every line of a banned viewer and keeps the others', async () => {
    const wrapper = mount(widget);

    wrappers.push(wrapper);
    handlers.ChatMessage!(chatLine('m1', 'bad', 'bad one'), 'ChatMessage');
    handlers.ChatMessage!(chatLine('m2', 'good', 'good one'), 'ChatMessage');
    handlers.ChatMessage!(chatLine('m3', 'bad', 'bad two'), 'ChatMessage');
    await settle();

    expect(wrapper.findAll(row)).toHaveLength(3);

    handlers.retract!({ authorUserId: 'bad', reason: 'ban' }, 'retract');
    await settle();

    expect(wrapper.findAll(row)).toHaveLength(1);
    expect(wrapper.text()).toContain('good one');
    expect(wrapper.text()).not.toContain('bad one');
  });

  it('removes one retracted message by its id and keeps the same viewer\'s other line', async () => {
    const wrapper = mount(widget);

    wrappers.push(wrapper);
    handlers.ChatMessage!(chatLine('m1', 'bad', 'first'), 'ChatMessage');
    handlers.ChatMessage!(chatLine('m2', 'bad', 'second'), 'ChatMessage');
    await settle();

    handlers.retract!({
      sourceMessageId: 'm1',
      authorUserId: 'bad',
      reason: 'delete',
    }, 'retract');

    await settle();

    expect(wrapper.findAll(row)).toHaveLength(1);
    expect(wrapper.text()).toContain('second');
  });

  it('drops a late line of the retracted viewer on arrival', async () => {
    const wrapper = mount(widget);

    wrappers.push(wrapper);
    handlers.retract!({ authorUserId: 'bad', reason: 'ban' }, 'retract');
    handlers.ChatMessage!(chatLine('m9', 'bad', 'late'), 'ChatMessage');
    await settle();

    expect(wrapper.findAll(row)).toHaveLength(0);
  });

  it.each([
    ['retract', {
      authorUserId: '222',
      authorPlatform: 'kick',
      reason: 'ban',
    }],
    ['UserMessagesCleared', { targetUserId: '222', targetPlatform: 'kick' }],
  ])('%s of a Kick viewer keeps the Twitch viewer with the same id', async (event, payload) => {
    const wrapper = mount(widget);

    wrappers.push(wrapper);
    handlers.ChatMessage!(chatLine('m1', '222', 'from twitch'), 'ChatMessage');
    handlers.ChatMessage!({ ...chatLine('m2', '222', 'from kick'), provider: 'kick' }, 'ChatMessage');
    await settle();
    handlers[event]!(payload, event);
    handlers.ChatMessage!(chatLine('m3', '222', 'twitch again'), 'ChatMessage');
    await settle();

    expect(wrapper.text()).toContain('from twitch');
    expect(wrapper.text()).toContain('twitch again');
    expect(wrapper.text()).not.toContain('from kick');
  });
});

describe('the alerts widget tells two platforms apart', () => {
  it('keeps the card of the Twitch viewer when the Kick viewer with the same id is banned', async () => {
    const wrapper = mount(Alerts);

    wrappers.push(wrapper);
    follow('222', 'TwitchViewer');

    handlers.cheer!({
      userId: '222',
      displayName: 'KickViewer',
      bits: 500,
      provider: 'kick',
    }, 'cheer');

    await settle();

    handlers.retract!({
      authorUserId: '222',
      authorPlatform: 'kick',
      reason: 'ban',
    }, 'retract');

    // A dropped card fades out first, so look after the fade.
    await vi.advanceTimersByTimeAsync(1000);

    expect(wrapper.find('.nnz-title').exists()).toBe(true);
    expect(wrapper.find('.nnz-title').text()).toContain('TwitchViewer');

    await vi.advanceTimersByTimeAsync(20_000);

    expect(wrapper.find('.nnz-title').exists()).toBe(false);
  });
});

describe.each([
  {
    name: 'the redemption alert',
    widget: RedemptionAlert,
    event: 'reward_redeemed',
    payload: {
      userDisplayName: 'RaidViewer',
      rewardTitle: 'Hydrate',
      cost: 100,
    },
    shown: '.card',
  },
  {
    name: 'the media pop',
    widget: MediaPop,
    event: 'media_pop_show',
    payload: {
      url: 'https://example.invalid/pop.png',
      kind: 'image',
      volume: 0,
      durationMs: 30_000,
    },
    shown: '.pop',
  },
  {
    name: 'the stage',
    widget: Stage,
    event: 'stage_effect',
    payload: {
      preset: 'run_across',
      text: 'raid',
      durationMs: 30_000,
    },
    shown: '.runner',
  },
  {
    name: 'the emote wall',
    widget: EmoteWall,
    event: 'ChatMessage',
    payload: {
      fragments: [{
        type: 'emote',
        emote: { provider: 'twitch', urls: { 2: 'https://example.invalid/emote.png' } },
      }],
    },
    shown: '.emote',
  },
  {
    name: 'the speech caption',
    widget: TtsCaption,
    event: 'tts_speak',
    payload: {
      text: 'raid words',
      user: 'RaidViewer',
      durationMs: 30_000,
    },
    shown: '.nnz-ttscaption',
  },
])('a lockdown empties $name', ({ widget, event, payload, shown }) => {
  it('takes what is on screen away', async () => {
    const wrapper = mount(widget);

    wrappers.push(wrapper);
    handlers[event]!(payload, event);
    await settle();

    expect(wrapper.find(shown).exists()).toBe(true);

    handlers.retract!({ reason: 'lockdown' }, 'retract');
    // A card fades out first, so look after the fade.
    await vi.advanceTimersByTimeAsync(1000);

    expect(wrapper.find(shown).exists()).toBe(false);
  });
});

describe.each([
  { name: 'the recent followers list', widget: RecentFollowers },
  { name: 'the event ticker', widget: EventTicker },
])('a lockdown on $name', ({ widget }) => {
  it('drops the names of the last minute and keeps an older one', async () => {
    vi.stubGlobal(
      'ResizeObserver',
      class {
        observe(): void {}
        unobserve(): void {}
        disconnect(): void {}
      },
    );

    const wrapper = mount(widget);
    const longAgo = new Date(Date.now() - 5 * 60_000).toISOString();

    wrappers.push(wrapper);
    handlers.follow!({ userId: '1', displayName: 'EarlyViewer' }, 'follow', { occurredAt: longAgo });
    follow('2', 'RaidViewer');
    await settle();

    expect(wrapper.text()).toContain('RaidViewer');

    handlers.retract!({ reason: 'lockdown' }, 'retract');
    await settle();

    expect(wrapper.text()).toContain('EarlyViewer');
    expect(wrapper.text()).not.toContain('RaidViewer');
  });
});

describe('the alerts widget drops the cards of a retracted viewer', () => {
  it('stops the card on screen and skips the queued cards of that viewer', async () => {
    const wrapper = mount(Alerts);

    wrappers.push(wrapper);
    follow('bad', 'BadViewer');
    follow('good', 'GoodViewer');
    follow('bad', 'BadViewerAgain');
    await settle();

    expect(wrapper.find('.nnz-title').text()).toContain('BadViewer');

    handlers.retract!({ authorUserId: 'bad', reason: 'ban' }, 'retract');
    await vi.advanceTimersByTimeAsync(1000);

    expect(wrapper.find('.nnz-title').text()).toContain('GoodViewer');

    await vi.advanceTimersByTimeAsync(20_000);

    expect(wrapper.find('.nnz-title').exists()).toBe(false);
    expect(wrapper.text()).not.toContain('BadViewer');
  });

  it('leaves a card of another viewer alone when a message-only retract arrives', async () => {
    const wrapper = mount(Alerts);

    wrappers.push(wrapper);
    follow('good', 'GoodViewer');
    await settle();
    handlers.retract!({ sourceMessageId: 'm1', reason: 'delete' }, 'retract');
    await settle();

    expect(wrapper.find('.nnz-title').text()).toContain('GoodViewer');
  });

  it('drops the card on screen and every waiting card when a lockdown starts', async () => {
    const wrapper = mount(Alerts);

    wrappers.push(wrapper);
    follow('one', 'FirstViewer');
    follow('two', 'SecondViewer');
    await settle();

    handlers.retract!({ reason: 'lockdown' }, 'retract');
    await vi.advanceTimersByTimeAsync(1000);

    expect(wrapper.find('.nnz-title').exists()).toBe(false);
  });
});
