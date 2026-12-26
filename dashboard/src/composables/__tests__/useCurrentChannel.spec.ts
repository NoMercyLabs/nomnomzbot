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

import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';

import type { ChannelSummary, ModeratedChannel } from '@/api/channels';

import {
  channelChoices,
  chosenChannelId,
  useCurrentChannel,
  type ChannelChoice,
} from '../useCurrentChannel';

const waiting = new Map<string, (entered: { id: string }) => void>();
const mutateAsync = vi.fn<(twitchId: string) => Promise<{ id: string }>>(
  (twitchId) =>
    new Promise<{ id: string }>((resolve) => {
      waiting.set(twitchId, resolve);
    }),
);

vi.mock('@/api/channels', () => ({
  moderatedChannelsQuery: {},
  myChannelsQuery: {},
  useMyChannels: () => ({
    data: ref([]),
    isPending: ref(false),
    isError: ref(false),
    isFetching: ref(false),
  }),
  useModeratedChannels: () => ({
    data: ref([]),
    isPending: ref(false),
    isError: ref(false),
    isFetching: ref(false),
  }),
  useEnterModeratedChannel: () => ({
    mutateAsync,
    isPending: ref(false),
  }),
}));

function notSetUp(login: string) {
  return {
    login,
    displayName: login,
    profileImageUrl: null,
    isLive: false,
    kind: 'moderated',
    channelId: null,
    twitchId: `${login}-twitch`,
    provider: 'twitch',
    chatColor: null,
    suspension: null,
  } as const satisfies ChannelChoice;
}

beforeEach(() => {
  waiting.clear();
  chosenChannelId.value = '';
});

// Stoney 2026-12-09: one streamer stood in the switcher twice after a rename on Twitch.
describe('a streamer who renamed on Twitch', () => {
  const setUp = {
    id: 'channel-id',
    login: 'old_name',
    displayName: 'New_Name',
    isLive: true,
    role: 'moderator',
    provider: 'twitch',
    twitchChannelId: '42',
  } as const satisfies ChannelSummary;

  const onTwitch = (id: string, login: string) => ({
    id,
    login,
    displayName: login,
    isOnboarded: false,
    isLive: true,
  }) as const satisfies ModeratedChannel;

  it('is listed once, under the new login', () => {
    const choices = channelChoices([setUp], [onTwitch('42', 'new_name')]);

    expect(choices.map((row) => [row.channelId, row.login])).toEqual([['channel-id', 'new_name']]);
  });

  it('does not hide another person who took the old login', () => {
    const choices = channelChoices([setUp], [onTwitch('77', 'old_name')]);

    expect(choices.map((row) => row.twitchId)).toEqual([null, '77']);
  });

  it('names the platform of a channel; one that is not set up here is on Twitch', () => {
    const choices = channelChoices(
      [{ ...setUp, provider: 'kick' }],
      [onTwitch('77', 'old_name')],
    );

    expect(choices.map((row) => row.provider)).toEqual(['kick', 'twitch']);
  });
});

describe('switching channels quickly', () => {
  it('keeps the last pick when the first pick finishes after it', async () => {
    const { choose } = useCurrentChannel();

    const first = choose(notSetUp('first'));
    const second = choose(notSetUp('second'));

    waiting.get('second-twitch')!({ id: 'second-id' });
    await second;
    waiting.get('first-twitch')!({ id: 'first-id' });
    await first;

    expect(chosenChannelId.value).toBe('second-id');
  });
});
