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

import { describe, expect, it, vi } from 'vitest';

import type { ChatLine } from '@/api/chat';
import { TwitchUserNotFoundError } from '@/api/community';
import { ApiError } from '@/api/errors';
import type { ChatSettings } from '@/api/modTools';
import { personOn } from '@/lib/person';

import { tokenAt } from '../composerSuggest';
import en from '../i18n/en.json';
import nl from '../i18n/nl.json';
import {
  askedBan,
  buildSlashTargets,
  isInterceptedSlash,
  runSlash,
  slashCommands,
  type SlashActions,
} from '../slashCommands';

const line = (id: string, userId: string, extra: Partial<ChatLine> = {}): ChatLine =>
  ({
    id,
    userId,
    username: userId,
    displayName: userId,
    ...extra,
  }) as ChatLine;

const viewerOne = { username: 'viewer_one', displayName: 'Viewer_One' };
const targets = buildSlashTargets([line('m9', 'u1', viewerOne)]);

// A name nobody typed in this chat: the fake Twitch lookup knows it by its login.
const stranger = {
  id: 'tw-77',
  login: 'far_away',
  displayName: 'Far_Away',
  createdAt: '2020-01-01T00:00:00Z',
};

// What the fake Twitch answers to a chat-mode change.
const twitchModes = {
  slowMode: false,
  slowModeDelay: 0,
  subscriberOnly: false,
  emotesOnly: false,
  followersOnly: false,
  followersOnlyDuration: 0,
  uniqueChatMode: false,
  nonModeratorChatDelay: false,
  nonModeratorChatDelayDuration: 0,
} as const satisfies ChatSettings;

type Payload = Parameters<SlashActions[keyof SlashActions]>[number];

// The fake platform: every call lands in `sent` as [action, payload], the way the server receives it.
function platform() {
  const sent: [string, Payload | undefined][] = [];

  function record<T extends Payload>(action: string) {
    return async (payload?: T): Promise<void> => {
      await Promise.resolve();
      sent.push([action, payload]);
    };
  }

  function answer<T extends Payload, R>(action: string, reply: R) {
    return async (payload: T): Promise<R> => {
      await record<T>(action)(payload);

      return reply;
    };
  }

  const actions = {
    ban: vi.fn<SlashActions['ban']>(record('ban')),
    unban: vi.fn<SlashActions['unban']>(record('unban')),
    timeout: vi.fn<SlashActions['timeout']>(record('timeout')),
    remove: vi.fn<SlashActions['remove']>(record('remove')),
    lookup: vi.fn<SlashActions['lookup']>(async (login) => {
      await Promise.resolve();

      if (login !== stranger.login)
        throw new TwitchUserNotFoundError('twitch user not found');

      return stranger;
    }),
    chatModes: vi.fn<SlashActions['chatModes']>(answer('chatModes', twitchModes)),
    clear: vi.fn<SlashActions['clear']>(record('clear')),
    raid: vi.fn<SlashActions['raid']>(record('raid')),
    unraid: vi.fn<SlashActions['unraid']>(record('unraid')),
    shoutout: vi.fn<SlashActions['shoutout']>(answer('shoutout', 'helix')),
    moderator: vi.fn<SlashActions['moderator']>(record('moderator')),
    vip: vi.fn<SlashActions['vip']>(answer('vip', null)),
    commercial: vi.fn<SlashActions['commercial']>(answer('commercial', null)),
    marker: vi.fn<SlashActions['marker']>(answer('marker', null)),
    announce: vi.fn<SlashActions['announce']>(record('announce')),
    bot: vi.fn<SlashActions['bot']>(record('bot')),
    color: vi.fn<SlashActions['color']>(answer('color', null)),
    whisper: vi.fn<SlashActions['whisper']>(record('whisper')),
  } as const satisfies SlashActions;

  return { sent, actions };
}

describe('runSlash: every Twitch command reaches the platform', () => {
  it.each([
    ['/ban viewer_one spam', 'ban', {
      targetUserId: 'u1',
      scope: 'this_channel',
      reason: 'spam',
    }],
    ['/unban viewer_one', 'unban', { targetUserId: 'u1', scope: 'this_channel' }],
    ['/untimeout @Viewer_One', 'unban', { targetUserId: 'u1', scope: 'this_channel' }],
    ['/timeout viewer_one 30 too loud', 'timeout', {
      targetUserId: 'u1',
      durationSeconds: 30,
      reason: 'too loud',
    }],
    ['/timeout viewer_one', 'timeout', {
      targetUserId: 'u1',
      durationSeconds: 600,
      reason: null,
    }],
    ['/delete Viewer_One', 'remove', 'm9'],
    ['/slow', 'chatModes', { slowMode: true, slowModeDelay: 30 }],
    ['/slow 10', 'chatModes', { slowMode: true, slowModeDelay: 10 }],
    ['/slowoff', 'chatModes', { slowMode: false }],
    ['/followers', 'chatModes', { followersOnly: true, followersOnlyDuration: 0 }],
    ['/followers 15', 'chatModes', { followersOnly: true, followersOnlyDuration: 15 }],
    ['/followers 2h', 'chatModes', { followersOnly: true, followersOnlyDuration: 120 }],
    ['/followers 1w', 'chatModes', { followersOnly: true, followersOnlyDuration: 10_080 }],
    ['/followersoff', 'chatModes', { followersOnly: false }],
    ['/subscribers', 'chatModes', { subscriberOnly: true }],
    ['/subscribersoff', 'chatModes', { subscriberOnly: false }],
    ['/emoteonly', 'chatModes', { emotesOnly: true }],
    ['/emoteonlyoff', 'chatModes', { emotesOnly: false }],
    ['/uniquechat', 'chatModes', { uniqueChatMode: true }],
    ['/uniquechatoff', 'chatModes', { uniqueChatMode: false }],
    ['/clear', 'clear', undefined],
    ['/raid far_away', 'raid', 'tw-77'],
    ['/unraid', 'unraid', undefined],
    ['/shoutout viewer_one', 'shoutout', { targetTwitchUserId: 'u1' }],
    ['/mod far_away', 'moderator', { person: personOn('twitch', 'tw-77'), moderator: true }],
    ['/unmod viewer_one', 'moderator', { person: personOn('twitch', 'u1'), moderator: false }],
    ['/vip viewer_one', 'vip', {
      person: personOn('twitch', 'u1'),
      name: 'Viewer_One',
      vip: true,
    }],
    ['/unvip far_away', 'vip', {
      person: personOn('twitch', 'tw-77'),
      name: 'Far_Away',
      vip: false,
    }],
    ['/commercial', 'commercial', 30],
    ['/commercial 90', 'commercial', 90],
    ['/marker', 'marker', null],
    ['/marker big play', 'marker', 'big play'],
    ['/announce raid in five', 'announce', 'raid in five'],
    ['/bot back in five', 'bot', 'back in five'],
    ['/color HotPink', 'color', 'HotPink'],
    ['/w far_away see you there', 'whisper', { toTwitchUserId: 'tw-77', message: 'see you there' }],
  ])('%s sends %s', async (text, action, payload) => {
    const { sent, actions } = platform();

    const result = await runSlash(text, targets, actions, 'twitch');

    expect(result.done).toBe(true);
    expect(sent).toEqual([[action, payload]]);
  });

  it('names who it acted on, found in chat or on Twitch', async () => {
    const { actions } = platform();

    expect(await runSlash('/vip far_away', targets, actions, 'twitch')).toEqual({
      done: true,
      key: 'vip',
      params: { name: 'Far_Away' },
    });
  });

  it('says the values it set', async () => {
    const { actions } = platform();

    expect(await runSlash('/slow 45', targets, actions, 'twitch')).toEqual({
      done: true,
      key: 'slow',
      params: { seconds: '45' },
    });
  });

  it('runs every Twitch command, none is left as "not available"', () => {
    const names = slashCommands.map((command) =>
      command.name);

    expect(names).toEqual(expect.arrayContaining([
      'untimeout',
      'slow',
      'slowoff',
      'followers',
      'followersoff',
      'subscribers',
      'subscribersoff',
      'emoteonly',
      'emoteonlyoff',
      'uniquechat',
      'uniquechatoff',
      'clear',
      'raid',
      'unraid',
      'shoutout',
      'mod',
      'unmod',
      'vip',
      'unvip',
      'commercial',
      'marker',
      'announce',
      'color',
      'w',
    ]));
  });
});

describe('runSlash: refusals say why and send nothing', () => {
  it.each([
    ['/nope', { key: 'unknownCommand', params: { name: 'nope' } }],
    ['/ban', { key: 'missingTarget', params: { name: 'ban' } }],
    ['/timeout viewer_one 0', { key: 'badNumber', params: { min: 1, max: 1_209_600 } }],
    ['/slow 1', { key: 'badNumber', params: { min: 3, max: 120 } }],
    ['/followers 4y', { key: 'badNumber', params: { min: 0, max: 129_600 } }],
    ['/commercial 500', { key: 'badNumber', params: { min: 1, max: 180 } }],
    ['/announce', { key: 'missingText', params: { name: 'announce' } }],
    ['/bot', { key: 'missingText', params: { name: 'bot' } }],
    ['/color', { key: 'missingText', params: { name: 'color' } }],
    ['/w viewer_one', { key: 'missingText', params: { name: 'w' } }],
    ['/vip ghost', { key: 'unknownTarget', params: { name: 'ghost' } }],
    ['/delete far_away', { key: 'unknownTarget', params: { name: 'far_away' } }],
  ])('%s is refused', async (text, reason) => {
    const { sent, actions } = platform();

    const result = await runSlash(text, targets, actions, 'twitch');

    expect(result).toEqual({ done: false, reason });
    expect(sent).toEqual([]);
  });

  it('carries the platform answer of a refused call', async () => {
    const { actions } = platform();
    const refusal = new ApiError('chat whisper', 403, { detail: 'Reconnect Twitch to allow whispers.' });

    actions.whisper.mockRejectedValue(refusal);

    expect(await runSlash('/w viewer_one hi', targets, actions, 'twitch')).toEqual({
      done: false,
      reason: { key: 'failed', params: { name: 'w' } },
      error: refusal,
    });
  });
});

// The Kick chatter has the name that the fake Twitch lookup knows as somebody else.
describe('runSlash: a name in a chat of more than one platform', () => {
  const farAwayName = { username: stranger.login, displayName: stranger.displayName };
  const onKick = line('k1', 'u1', { ...farAwayName, provider: 'kick' });
  const onTwitch = line('t1', 'tw-77', { ...farAwayName, provider: 'twitch' });
  const personCommands = [
    'ban',
    'unban',
    'timeout',
    'untimeout',
    'mod',
    'unmod',
    'vip',
    'unvip',
    'shoutout',
    'w',
  ] as const;

  const typed = (command: string): string =>
    command === 'w'
      ? '/w far_away hi'
      : `/${command} far_away`;

  async function run(text: string, lines: ChatLine[], channelPlatform: string | null) {
    const { sent, actions } = platform();
    const result = await runSlash(text, buildSlashTargets(lines), actions, channelPlatform);

    return { sent, result };
  }

  it.each(personCommands)('/%s on a Kick chatter acts on nobody in a Twitch channel', async (command) => {
    const { sent, result } = await run(typed(command), [onKick], 'twitch');

    expect(sent).toEqual([]);

    expect(result).toEqual({
      done: false,
      reason: { key: 'unreachable', params: { command, name: 'far_away' } },
    });
  });

  it.each([...personCommands, 'delete'])('/%s does not guess between two people with one name', async (command) => {
    const { sent, result } = await run(typed(command), [onKick, onTwitch], 'twitch');

    expect(sent).toEqual([]);

    expect(result).toEqual({
      done: false,
      reason: { key: 'sameName', params: { name: 'far_away' } },
    });
  });

  it.each([
    ['/timeout far_away', 'unreachable'],
    ['/vip far_away', 'unreachable'],
  ])('%s never takes a looked-up Twitch person in a Kick channel', async (text, key) => {
    const { sent, result } = await run(text, [], 'kick');

    expect(sent).toEqual([]);
    expect(result).toMatchObject({ done: false, reason: { key } });
  });

  it('acts on nobody while the platform of the channel is not known', async () => {
    const { sent } = await run('/timeout far_away', [onTwitch], null);

    expect(sent).toEqual([]);
  });

  it('times out a Kick chatter in a Kick channel, and cannot make them a VIP', async () => {
    const timeout = await run('/timeout far_away 30', [onKick], 'kick');
    const vip = await run('/vip far_away', [onKick], 'kick');

    expect(timeout.sent).toEqual([['timeout', {
      targetUserId: 'u1',
      durationSeconds: 30,
      reason: null,
    }]]);

    expect(vip.sent).toEqual([]);
  });

  it('deletes the line of a Kick chatter', async () => {
    const { sent } = await run('/delete far_away', [onKick], 'twitch');

    expect(sent).toEqual([['remove', 'k1']]);
  });

  it('raids the Twitch channel of that name, not the Kick chatter', async () => {
    const { sent } = await run('/raid far_away', [onKick], 'twitch');

    expect(sent).toEqual([['raid', 'tw-77']]);
  });

  it.each([
    ['English', en.dashboard.chat.composer.slash.reason],
    ['Dutch', nl.dashboard.chat.composer.slash.reason],
  ])('has a sentence for each of these refusals in %s', (_language, sentences) => {
    expect(Object.keys(sentences)).toEqual(expect.arrayContaining(['unreachable', 'sameName']));
  });
});

describe('askedBan', () => {
  it('asks the ban dialog for a chatter with the reason', () => {
    expect(askedBan('/ban Viewer_One spam bot', targets, 'twitch')).toEqual({
      userId: 'u1',
      displayName: 'Viewer_One',
      reason: 'spam bot',
    });
  });

  it.each(['/ban ghost', '/timeout viewer_one', 'ban viewer_one'])('%s asks nothing', (text) => {
    expect(askedBan(text, targets, 'twitch')).toBeNull();
  });

  it.each([
    ['a Kick chatter', ['kick']],
    ['one of two people with the same name', ['kick', 'twitch']],
  ])('asks nothing about %s in a Twitch channel', (_who, providers) => {
    const lines = providers.map((provider) =>
      line(`${provider}-1`, 'u1', { ...viewerOne, provider }));

    expect(askedBan('/ban viewer_one', buildSlashTargets(lines), 'twitch')).toBeNull();
  });
});

describe('buildSlashTargets', () => {
  it('keeps the newest message id per user', () => {
    const result = buildSlashTargets([line('old', 'u1'), line('other', 'u2'), line('new', 'u1')]);

    expect(result.map((target) => target.lastMessageId)).toEqual(['new', 'other']);
  });

  it('keeps a Kick person and a Twitch person with the same number apart', () => {
    const result = buildSlashTargets([
      line('k1', '55', { provider: 'kick' }),
      line('t1', '55', { provider: 'twitch' }),
    ]);

    expect(result.map((target) => target.person)).toEqual([
      personOn('twitch', '55'),
      personOn('kick', '55'),
    ]);
  });

  it('skips removed lines and non-chat kinds', () => {
    const result = buildSlashTargets([
      line('real', 'u1'),
      line('gone', 'u1', { removed: 'deleted' }),
      line('event', 'u1', { kind: 'reward' as ChatLine['kind'] }),
    ]);

    expect(result[0]?.lastMessageId).toBe('real');
  });

  it('never names the bot as a person to time out, ban or delete', () => {
    const result = buildSlashTargets([
      line('real', 'u1'),
      line('raid', 'bot', { botReplyKind: 'need_to_know' }),
    ]);

    expect(result.map((target) => target.lastMessageId)).toEqual(['real']);
  });
});

// The "/" list showed "<user> [seconds] [reason]" in English to a Dutch reader.
describe('the argument words of the "/" commands', () => {
  const names = [...new Set(slashCommands.flatMap(({ takes }) =>
    takes.map(({ name }) =>
      name)))];

  it.each([
    ['English', en.dashboard.chat.composer.argument],
    ['Dutch', nl.dashboard.chat.composer.argument],
  ])('exist in %s', (_language, words) => {
    expect(names.filter((name) =>
      !(name in words))).toEqual([]);
  });

  it('name what /timeout takes, the user required and the rest optional', () => {
    const timeout = slashCommands.find(({ name }) =>
      name === 'timeout')!;

    expect(timeout.takes.map(({ name, required }) =>
      [name, required])).toEqual([['user', true], ['seconds', false], ['reason', false]]);
  });
});

describe('isInterceptedSlash', () => {
  it.each(['/ban bob', '/slow 5', '/TIMEOUT bob', '/w bob hi'])('%s is a command line', (text) => {
    expect(isInterceptedSlash(text)).toBe(true);
  });

  it.each(['/me waves', '/shrug', 'hello /ban', '/'])('%s is sent as chat', (text) => {
    expect(isInterceptedSlash(text)).toBe(false);
  });
});

describe('slash token', () => {
  it('opens only at the start of the line', () => {
    expect(tokenAt('/ti', 3)).toMatchObject({
      trigger: '/',
      query: 'ti',
      start: 0,
    });

    expect(tokenAt('hello /ti', 9)).toBeNull();
    expect(tokenAt('/ban bob', 8)).toBeNull();
  });
});
