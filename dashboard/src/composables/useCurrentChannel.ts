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

import { useLocalStorage } from '@vueuse/core';
import { computed, ref, watch, type ComputedRef } from 'vue';

import {
  moderatedChannelsQuery,
  myChannelsQuery,
  useEnterModeratedChannel,
  useModeratedChannels,
  useMyChannels,
  type ChannelSummary,
  type ChannelSuspension,
  type ModeratedChannel,
} from '@/api/channels';
import { ensureQuery } from '@/api/queryClient';
import { merge } from '@/lib/array';

export type ChannelChoice = {
  login: string;
  displayName: string;
  profileImageUrl: string | null;
  // Null when Twitch gave no live state for a channel the person moderates that is not set up here.
  isLive: boolean | null;
  kind: 'own' | 'moderated';
  // The platform the channel is on ("twitch", "kick"): its moderation reaches the people there.
  provider: string;
  // Null until the channel is set up in this bot; choosing it sets it up in moderator mode first.
  channelId: string | null;
  twitchId: string | null;
  // The streamer's chat color (#RRGGBB), the theme accent while this channel is managed.
  chatColor: string | null;
  // Set while the platform has suspended the channel: the frame then shows why and how to reach the platform.
  suspension: ChannelSuspension | null;
};

export type CurrentChannel = {
  channels: ComputedRef<readonly ChannelChoice[]>;
  current: ComputedRef<ChannelChoice | null>;
  channelId: ComputedRef<string | null>;
  isPending: ComputedRef<boolean>;
  // Both channel lists have answered, so an absent channel is truly absent.
  isLoaded: ComputedRef<boolean>;
  // The saved channel is gone from both lists: the pin was cleared and the person sees the own channel instead.
  lostPin: ComputedRef<boolean>;
  dismissLostPin: () => void;
  choose: (choice: ChannelChoice) => Promise<boolean>;
};

// The channel being managed. It outlives a reload and is shared by every part of the frame.
export const chosenChannelId = useLocalStorage<string>('nnz.channel', '');

// Counts the picks, so only the newest one sets the channel.
let latestPick = 0;

// The set-ups in flight by Twitch id: a second pick of the same channel waits for the first instead of asking again.
const settingUp = new Map<string, Promise<{ id: string } | null>>();

// True from the moment a saved channel proved gone until the person reads the notice.
const lostChannelPin = ref(false);

let pinChecked = false;

// The pin as the page found it. Only this saved pin is checked: a pin set later names a channel the lists may not hold yet.
let pinAtLoad: string | null = null;

// Makes the next settled lists check the saved pin again (a fresh page load; specs).
export function resetPinCheck(): void {
  pinChecked = false;
  pinAtLoad = null;
}

// The channels the person reaches: the ones set up here, then the Twitch channels they moderate that are not.
export function channelChoices(
  rows: readonly ChannelSummary[],
  moderatedRows: readonly ModeratedChannel[],
): readonly ChannelChoice[] {
  // The Twitch id is the one thing a rename keeps. The moderated list comes straight from Twitch, so its login is
  // the newest one.
  const twitchLogins = new Map(moderatedRows.map((row) => [row.id, row.login]));
  const known = new Set(rows.map((row) => row.twitchChannelId));
  const own = rows.map((row) => ({
    login: twitchLogins.get(row.twitchChannelId ?? '') ?? row.login,
    displayName: row.displayName,
    profileImageUrl: row.profileImageUrl ?? null,
    isLive: row.isLive,
    kind: row.role === 'broadcaster'
      ? 'own'
      : 'moderated',
    provider: row.provider,
    channelId: row.id,
    twitchId: null,
    chatColor: row.chatColor ?? null,
    suspension: row.suspension ?? null,
  } as const satisfies ChannelChoice));
  const notSetUp = moderatedRows
    .filter((row) => !known.has(row.id))
    .map((row) => ({
      login: row.login,
      displayName: row.displayName,
      profileImageUrl: row.profileImageUrl ?? null,
      isLive: row.isLive ?? null,
      kind: 'moderated',
      provider: 'twitch',
      channelId: null,
      twitchId: row.id,
      chatColor: null,
      suspension: null,
    } as const satisfies ChannelChoice));

  return merge(own, notSetUp);
}

// The chosen channel, else the person's own, else any that is set up.
export function pickCurrent(
  choices: readonly ChannelChoice[],
  chosenId: string,
): ChannelChoice | null {
  return (
    choices.find((row) => row.channelId !== null && row.channelId === chosenId) ??
    choices.find((row) => row.kind === 'own') ??
    choices.find((row) => row.channelId !== null) ??
    null
  );
}

// The login of the channel being managed, read outside a component (the router waits for it). Null for a person with no channel.
// A failed list is not retried here: a navigation must not wait out the retry back-off of a list that is down.
export async function currentChannelLogin(): Promise<string | null> {
  const [mine, moderated] = await Promise.all([
    ensureQuery(myChannelsQuery),
    ensureQuery(moderatedChannelsQuery),
  ]);

  return pickCurrent(channelChoices(mine, moderated), chosenChannelId.value)?.login ?? null;
}

export function useCurrentChannel(): CurrentChannel {
  const mine = useMyChannels();
  const moderated = useModeratedChannels();
  const enter = useEnterModeratedChannel();

  const channels = computed(() =>
    channelChoices(mine.data.value ?? [], moderated.data.value ?? []),
  );
  const current = computed(() => pickCurrent(channels.value, chosenChannelId.value));

  const isLoaded = computed(
    () =>
      !mine.isPending.value &&
      !moderated.isPending.value &&
      !mine.isError.value &&
      !moderated.isError.value,
  );
  const isSettled = computed(
    () => isLoaded.value && !mine.isFetching.value && !moderated.isFetching.value,
  );

  pinAtLoad ??= chosenChannelId.value;

  // The pin saved from an earlier visit is checked once, when the lists first settle.
  watch(
    [isSettled, channels],
    () => {
      if (!isSettled.value || pinChecked) return;

      pinChecked = true;
      const pinned = pinAtLoad;
      const held = channels.value.some((row) => row.channelId === pinned);

      if (pinned === '' || pinned === null || held || chosenChannelId.value !== pinned) return;

      lostChannelPin.value = true;
      chosenChannelId.value = '';
    },
    { immediate: true },
  );

  async function setUp(twitchId: string): Promise<{ id: string } | null> {
    const running = settingUp.get(twitchId) ?? enter.mutateAsync(twitchId);

    settingUp.set(twitchId, running);

    try {
      return await running;
    } finally {
      settingUp.delete(twitchId);
    }
  }

  // True when the pick was applied; false when it failed or a later pick replaced it (the caller then stops).
  async function choose(choice: ChannelChoice): Promise<boolean> {
    latestPick += 1;
    const pick = latestPick;

    if (choice.channelId) {
      chosenChannelId.value = choice.channelId;

      return true;
    }

    if (!choice.twitchId)
      return false;

    const entered = await setUp(choice.twitchId);

    // A later pick wins: a slow set-up of an earlier pick must not switch back.
    if (!entered || pick !== latestPick)
      return false;

    chosenChannelId.value = entered.id;

    return true;
  }

  return {
    channels,
    current,
    channelId: computed(() => current.value?.channelId ?? null),
    isPending: computed(() => enter.isPending.value),
    // A failed list is not a loaded one: a refused request must never read as "no access to this channel".
    isLoaded,
    lostPin: computed(() => lostChannelPin.value),
    dismissLostPin: () => {
      lostChannelPin.value = false;
    },
    choose,
  } as const satisfies CurrentChannel;
}
