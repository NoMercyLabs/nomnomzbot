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
import { nextTick, ref } from 'vue';

import { chosenChannelId, resetPinCheck, useCurrentChannel } from '@/composables/useCurrentChannel';

const mutateAsync = vi.fn<(twitchId: string) => Promise<{ id: string } | null>>();
const moderatedFailed = vi.hoisted(() => ({ value: false }));

const refreshing = await vi.hoisted(async () => {
  const { ref: makeRef } = await import('vue');

  return makeRef(false);
});

vi.mock('@/api/channels', () => ({
  useMyChannels: () => ({
    isPending: ref(false),
    isError: ref(false),
    isFetching: refreshing,
    data: ref([
      {
        id: 'own-id',
        twitchChannelId: 'tw-0',
        login: 'streamer',
        displayName: 'Streamer',
        profileImageUrl: null,
        isLive: true,
        role: 'broadcaster',
      },
      {
        id: 'mod-id',
        twitchChannelId: 'tw-1',
        login: 'friend',
        displayName: 'Friend',
        profileImageUrl: null,
        isLive: false,
        role: 'moderator',
      },
    ]),
  }),
  useModeratedChannels: () => ({
    isPending: ref(false),
    isError: ref(moderatedFailed.value),
    isFetching: ref(false),
    data: ref([
      {
        id: 'tw-1',
        login: 'friend',
        displayName: 'Friend',
        isOnboarded: true,
      },
      {
        id: 'tw-2',
        login: 'newplace',
        displayName: 'NewPlace',
        isOnboarded: false,
        profileImageUrl: 'https://cdn.example/newplace.png',
        isLive: true,
      },
    ]),
  }),
  useEnterModeratedChannel: () => ({ mutateAsync, isPending: ref(false) }),
}));

beforeEach(() => {
  localStorage.clear();
  chosenChannelId.value = '';
  useCurrentChannel().dismissLostPin();
  resetPinCheck();
  mutateAsync.mockReset();
  moderatedFailed.value = false;
  refreshing.value = false;
});

describe('the channel being managed', () => {
  it('is loaded when both lists answered', () => {
    expect(useCurrentChannel().isLoaded.value).toBe(true);
  });

  it('is not loaded when a list failed, so a refused request never reads as no access', () => {
    moderatedFailed.value = true;

    expect(useCurrentChannel().isLoaded.value).toBe(false);
  });

  it('lists the own channel, the set-up moderated channel once, and the one not set up yet', () => {
    const channels = useCurrentChannel();

    expect(channels.channels.value.map((row) => [row.login, row.kind, row.channelId])).toEqual([
      ['streamer', 'own', 'own-id'],
      ['friend', 'moderated', 'mod-id'],
      ['newplace', 'moderated', null],
    ]);
  });

  it('shows the Twitch picture and live state of a moderated channel that is not set up', () => {
    const newPlace = useCurrentChannel().channels.value.find((row) => row.login === 'newplace');

    expect(newPlace).toMatchObject({
      profileImageUrl: 'https://cdn.example/newplace.png',
      isLive: true,
    });
  });

  it('writes the chosen channel to nnz.channel and makes it the current one', async () => {
    const channels = useCurrentChannel();

    expect(channels.channelId.value).toBe('own-id');

    const friend = channels.channels.value[1]!;

    await channels.choose(friend);

    expect(localStorage.getItem('nnz.channel')).toBe('mod-id');
    expect(channels.current.value?.login).toBe('friend');
    expect(channels.channelId.value).toBe('mod-id');
    expect(mutateAsync).not.toHaveBeenCalled();
  });

  it('sets a channel up in moderator mode first, then chooses the id it got back', async () => {
    mutateAsync.mockResolvedValue({ id: 'fresh-id' });
    const channels = useCurrentChannel();

    await channels.choose(channels.channels.value[2]!);

    expect(mutateAsync).toHaveBeenCalledWith('tw-2');
    expect(localStorage.getItem('nnz.channel')).toBe('fresh-id');
  });

  it('asks the bot once when the same channel is picked twice before the first answer', async () => {
    let answer: (value: { id: string }) => void = () => undefined;

    mutateAsync.mockReturnValue(new Promise((resolve) => {
      answer = resolve;
    }));

    const channels = useCurrentChannel();
    const newPlace = channels.channels.value[2]!;
    const first = channels.choose(newPlace);
    const second = channels.choose(newPlace);

    answer({ id: 'fresh-id' });
    await Promise.all([first, second]);

    expect(mutateAsync).toHaveBeenCalledTimes(1);
    expect(chosenChannelId.value).toBe('fresh-id');
  });
});

describe('a pin to a channel the person lost', () => {
  it('is detected, cleared, and explained instead of silently showing the own channel', () => {
    chosenChannelId.value = 'gone-id';
    const channels = useCurrentChannel();

    expect(channels.lostPin.value).toBe(true);
    expect(chosenChannelId.value).toBe('');
    expect(channels.current.value?.login).toBe('streamer');
  });

  it('is not claimed while a list failed, because the channel may still be there', () => {
    moderatedFailed.value = true;
    chosenChannelId.value = 'gone-id';
    const channels = useCurrentChannel();

    expect(channels.lostPin.value).toBe(false);
    expect(chosenChannelId.value).toBe('gone-id');
  });

  it('is not claimed for a pin that still names a channel, or for no pin at all', () => {
    chosenChannelId.value = 'mod-id';

    expect(useCurrentChannel().lostPin.value).toBe(false);

    chosenChannelId.value = '';

    expect(useCurrentChannel().lostPin.value).toBe(false);
  });

  it('goes away once the person has read it', () => {
    chosenChannelId.value = 'gone-id';
    const channels = useCurrentChannel();

    channels.dismissLostPin();

    expect(channels.lostPin.value).toBe(false);
  });

  it('is not claimed for a pin set after the page loaded, while the lists are still refreshing', async () => {
    refreshing.value = true;
    const channels = useCurrentChannel();

    chosenChannelId.value = 'set-up-just-now';
    refreshing.value = false;
    await nextTick();

    expect(channels.lostPin.value).toBe(false);
    expect(chosenChannelId.value).toBe('set-up-just-now');
  });
});

describe('a pick that a later pick replaced', () => {
  it('says it was not applied, so the caller does not move the address', async () => {
    let answerFirst: (value: { id: string }) => void = () => undefined;

    mutateAsync.mockReturnValueOnce(
      new Promise((resolve) => {
        answerFirst = resolve;
      }),
    );

    const channels = useCurrentChannel();
    const first = channels.choose(channels.channels.value[2]!);
    const second = await channels.choose(channels.channels.value[1]!);

    answerFirst({ id: 'fresh-id' });

    expect(second).toBe(true);
    expect(await first).toBe(false);
    expect(chosenChannelId.value).toBe('mod-id');
  });
});
