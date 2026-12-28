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

import { QueryClient } from '@tanstack/vue-query';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { actionRequiredKey } from '@/api/actionRequired';
import { eventJournalKey } from '@/api/eventJournal';
import {
  activityKey,
  botStatusKey,
  connectionsKey,
  homeStatsKey,
  reviewQueueKey,
} from '@/api/home';
import { giveawaysKey } from '@/api/giveaways';
import { gamesKey } from '@/api/games';
import { guestStarKey } from '@/api/guestStar';
import { quotesKey } from '@/api/quotes';
import { pollHistoryKey, pollsKey, predictionsKey, timersKey } from '@/api/liveOps';
import { suspiciousFlagKey } from '@/api/moderation';
import { sharedRestrictionsKey } from '@/api/sharedRestrictions';
import {
  musicConfigKey,
  musicHistoryKey,
  musicQueueKey,
  musicTopRequestersKey,
  type MusicQueue,
  type NowPlaying,
} from '@/api/music';
import { currencyConfigKey, earningRulesKey, savingsJarsKey } from '@/api/economy';
import { communityListsKey, viewerProfilesKey } from '@/api/people';
import { actionMatrixKey, membersKey, personGrantsKey } from '@/api/permissions';
import { pipelinesKey } from '@/api/pipelines';
import { redemptionsKey, rewardsKey, type Redemption } from '@/api/rewards';
import { adScheduleKey, streamInfoKey } from '@/api/stream';
import { vtsConnectionKey, vtsInventoryKey } from '@/api/vts';

import { FakeHubConnection, fakeSignalR } from './fakeSignalR';

vi.mock('@microsoft/signalr', (importOriginal) =>
  fakeSignalR(importOriginal));

type Keys = (channelId: string | null) => unknown[];

// The same key api/eventResponses.ts builds; that module is not imported so this spec stands alone.
const eventResponsesKey: Keys = (channelId) => ['channels', channelId, 'event-responses'];

// The flag of one person: the event names no person, so it must reach the profile that is open.
const personFlagKey: Keys = (channelId) => suspiciousFlagKey(channelId, 'u1');

async function started(): Promise<[QueryClient, FakeHubConnection]> {
  const hub = await import('../dashboardHub');
  const queries = new QueryClient();

  await hub.startDashboardHub(queries);
  await hub.watchChannel('c1');

  return [queries, FakeHubConnection.at(FakeHubConnection.instances.length - 1)];
}

function seed(queries: QueryClient, keys: readonly Keys[]): void {
  for (const key of keys) {
    queries.setQueryData(key('c1'), []);
    queries.setQueryData(key('other'), []);
  }
}

function staleFor(queries: QueryClient, keys: readonly Keys[], channelId: string): boolean[] {
  return keys.map((key) => queries.getQueryState(key(channelId))?.isInvalidated === true);
}

beforeEach(() => {
  vi.resetModules();
  FakeHubConnection.instances = [];
});

const everyKey: Keys[] = [
  homeStatsKey,
  activityKey,
  reviewQueueKey,
  connectionsKey,
  botStatusKey,
  timersKey,
  pollsKey,
  predictionsKey,
  pollHistoryKey,
  adScheduleKey,
  streamInfoKey,
  musicQueueKey,
  musicHistoryKey,
  musicTopRequestersKey,
  musicConfigKey,
  rewardsKey,
  eventResponsesKey,
  pipelinesKey,
  actionRequiredKey,
  communityListsKey,
  currencyConfigKey,
  earningRulesKey,
  savingsJarsKey,
  giveawaysKey,
  vtsConnectionKey,
  vtsInventoryKey,
  actionMatrixKey,
  membersKey,
  personGrantsKey,
  eventJournalKey,
  quotesKey,
  gamesKey,
  guestStarKey,
  personFlagKey,
  sharedRestrictionsKey,
];

// Each hub event with the keys it must mark stale for the joined channel.
const eventKeys: (readonly [string, unknown, readonly Keys[]])[] = [
  [
    'MusicStateChanged',
    { isPlaying: true, currentTrack: null },
    [musicQueueKey, musicHistoryKey, musicTopRequestersKey],
  ],
  // Owner 2026-10-14: "i queued a song and it took too long to show up, why is this not socket based?"
  // The server sends the queue change as a ChannelEvent (DashboardNotifier.NotifyChannelAsync), not as a hub method.
  [
    'ChannelEvent',
    {
      type: 'sr_queue_changed',
      broadcasterId: 'x',
      data: { items: [] },
    },
    [homeStatsKey, activityKey, musicQueueKey, musicHistoryKey, musicTopRequestersKey],
  ],
  // S-PD-11: the director state (paused by you, blocked) arrives as the one music.nowPlaying ChannelEvent.
  [
    'ChannelEvent',
    {
      type: 'music.nowPlaying',
      broadcasterId: 'x',
      data: { state: 'pausedByOwner' },
    },
    [homeStatsKey, activityKey, musicQueueKey, musicHistoryKey, musicTopRequestersKey],
  ],
  ['RewardRedeemed', { broadcasterId: 'x' }, [homeStatsKey, activityKey]],
  ['RedemptionStatusChanged', { broadcasterId: 'x' }, [homeStatsKey, activityKey]],
  ['RewardChanged', { broadcasterId: 'x', action: 'updated' }, [rewardsKey]],
  [
    'AlertTriggered',
    {
      type: 'poll_begin',
      message: null,
      data: null,
    },
    [
      homeStatsKey,
      activityKey,
      reviewQueueKey,
      pollsKey,
      predictionsKey,
      pollHistoryKey,
      adScheduleKey,
    ],
  ],
  [
    'PermissionChanged',
    {
      subjectType: 'user',
      subjectId: 'u',
      resourceType: 'x',
      resourceId: 'y',
      value: 1,
    },
    [communityListsKey, actionMatrixKey, membersKey, personGrantsKey],
  ],
  [
    'ObsBridgeStateChanged',
    {
      broadcasterId: 'x',
      instanceCount: 1,
      hasLeader: true,
    },
    [connectionsKey, botStatusKey],
  ],
  ['ObsLiveStateChanged', { broadcasterId: 'x' }, [connectionsKey, botStatusKey]],
  [
    'VtsStatusChanged',
    { broadcasterId: 'x', status: 'connected' },
    [connectionsKey, botStatusKey, vtsConnectionKey, vtsInventoryKey],
  ],
  // Owner 2026-10-15: "ALL data must be live updates as it happens". The server sends each poll,
  // prediction and chat poll change as a ChannelEvent; the history list follows every one of them.
  ...['poll_begin', 'poll_progress', 'poll_end'].map(
    (type) =>
      [
        'ChannelEvent',
        {
          type,
          broadcasterId: 'x',
          data: null,
        },
        [homeStatsKey, activityKey, pollsKey, pollHistoryKey],
      ] as const satisfies readonly [string, unknown, Keys[]],
  ),
  ...['prediction_begin', 'prediction_progress', 'prediction_lock', 'prediction_end'].map(
    (type) =>
      [
        'ChannelEvent',
        {
          type,
          broadcasterId: 'x',
          data: null,
        },
        [homeStatsKey, activityKey, predictionsKey, pollHistoryKey],
      ] as const satisfies readonly [string, unknown, Keys[]],
  ),
  [
    'ChannelEvent',
    {
      type: 'ChatPollChanged',
      broadcasterId: 'x',
      data: null,
    },
    [homeStatsKey, activityKey, pollHistoryKey],
  ],
  [
    'ChannelEvent',
    {
      type: 'GiveawayChanged',
      broadcasterId: 'x',
      data: { giveawayId: 'g1', change: 'drawn' },
    },
    [homeStatsKey, activityKey, giveawaysKey],
  ],
  [
    'ChannelEvent',
    {
      type: 'follow',
      broadcasterId: 'x',
      data: null,
    },
    [homeStatsKey, activityKey],
  ],
  [
    'CommandExecuted',
    {
      broadcasterId: 'x',
      commandName: 'hug',
      succeeded: true,
    },
    [homeStatsKey, activityKey],
  ],
  [
    'ModAction',
    {
      action: 'ban',
      targetUserId: 't',
      broadcasterId: 'x',
    },
    [homeStatsKey, activityKey, reviewQueueKey, communityListsKey],
  ],
  [
    'StreamStatusChanged',
    {
      isLive: true,
      streamId: 's',
      title: null,
      gameName: null,
      startedAt: null,
    },
    [homeStatsKey, activityKey, botStatusKey, adScheduleKey],
  ],
  [
    'StreamInfoChanged',
    {
      broadcasterId: 'x',
      title: 't',
      gameName: 'g',
    },
    // The chat player's title reads the stream info, so a title change reaches it at once.
    [homeStatsKey, streamInfoKey],
  ],
];

describe('live events refresh the data they change', () => {
  it.each(eventKeys)(
    '%s marks its keys stale for the joined channel only',
    async (event, payload, keys) => {
      const [queries, connection] = await started();

      seed(queries, everyKey);
      connection.receive(event, payload);

      expect(staleFor(queries, keys, 'c1')).toEqual(keys.map(() => true));
      expect(staleFor(queries, keys, 'other')).toEqual(keys.map(() => false));

      const untouched = everyKey.filter((key) => !keys.includes(key));

      expect(staleFor(queries, untouched, 'c1')).toEqual(untouched.map(() => false));
    },
  );
});

describe('the music panel shows the forecast song at the predicted end', () => {
  const playing: NowPlaying = {
    trackName: 'Song A',
    artist: 'Artist A',
    album: 'Album A',
    imageUrl: 'https://img.example/a.jpg',
    durationMs: 200_000,
    progressMs: 199_000,
    isPlaying: true,
    volume: 40,
    requestedBy: 'viewer1',
    requesterId: 'u1',
    requesterColor: '#FF69B4',
    provider: 'spotify',
    shuffleState: false,
    repeatState: 'off',
    canSetShuffle: true,
    canSetRepeat: true,
    canSkipNext: true,
    canSkipPrevious: true,
    canSeek: true,
    canPause: true,
    canResume: true,
    trackUri: 'spotify:track:a',
    engine: 'spotify',
    itemId: 'item-a',
    title: 'Song A',
    artists: ['Artist A'],
    albumArtUrl: 'https://img.example/a.jpg',
    muted: false,
    state: 'playing',
    isSaved: true,
  };

  const forecast = {
    isPlaying: true,
    isForecast: true,
    currentTrack: {
      trackName: 'Song B',
      artist: 'Artist B',
      album: 'Album B',
      albumArtUrl: 'https://img.example/b.jpg',
      durationMs: 180_000,
      provider: 'spotify',
      progressMs: 0,
      observedAt: '2026-01-01T00:00:07.0000000+00:00',
      trackUri: 'spotify:track:b',
    },
  };

  it('writes the next song into the cached panel without a refetch', async () => {
    const [queries, connection] = await started();

    queries.setQueryData<MusicQueue>(musicQueueKey('c1'), {
      nowPlaying: playing,
      queue: [],
      requestsOpen: true,
    });

    connection.receive('MusicStateChanged', forecast);

    const shown = queries.getQueryData<MusicQueue>(musicQueueKey('c1'))?.nowPlaying;

    expect(shown).toMatchObject({
      trackName: 'Song B',
      title: 'Song B',
      artist: 'Artist B',
      artists: ['Artist B'],
      album: 'Album B',
      imageUrl: 'https://img.example/b.jpg',
      albumArtUrl: 'https://img.example/b.jpg',
      durationMs: 180_000,
      progressMs: 0,
      isPlaying: true,
      trackUri: 'spotify:track:b',
      requestedBy: null,
      requesterId: null,
      requesterColor: null,
      itemId: null,
      isSaved: null,
      volume: 40,
    });

    expect(queries.getQueryState(musicQueueKey('c1'))?.isInvalidated).toBe(false);
  });

  it('writes nothing when the panel was never loaded', async () => {
    const [queries, connection] = await started();

    connection.receive('MusicStateChanged', forecast);

    expect(queries.getQueryData(musicQueueKey('c1'))).toBeUndefined();
  });
});

describe('the redemption queue follows the hub without a refetch', () => {
  const row = (redemptionId: string, status: string): Redemption => ({
    redemptionId,
    rewardId: 'r1',
    rewardTitle: 'Hydrate',
    platform: 'twitch',
    userId: 'u1',
    userDisplayName: 'Viewer',
    cost: 500,
    status,
    redeemedAt: '2026-10-15T12:00:00Z',
  });

  it('puts a new redemption at the top as waiting, once', async () => {
    const [queries, connection] = await started();

    queries.setQueryData(redemptionsKey('c1'), [row('d1', 'unfulfilled')]);

    const payload = {
      broadcasterId: 'x',
      rewardId: 'r1',
      rewardTitle: 'Hydrate',
      redemptionId: 'd2',
      userId: 'u2',
      userDisplayName: 'Other',
      cost: 500,
      userInput: 'hello',
      timestamp: '2026-10-15T12:05:00Z',
    };

    connection.receive('RewardRedeemed', payload);
    connection.receive('RewardRedeemed', payload);

    const rows = queries.getQueryData<Redemption[]>(redemptionsKey('c1')) ?? [];

    expect(rows.map((entry) => [entry.redemptionId, entry.status, entry.userInput])).toEqual([
      ['d2', 'unfulfilled', 'hello'],
      ['d1', 'unfulfilled', undefined],
    ]);

    expect(queries.getQueryState(redemptionsKey('c1'))?.isInvalidated).toBe(false);
  });

  it('rewrites the status of the row Twitch changed', async () => {
    const [queries, connection] = await started();

    queries.setQueryData(redemptionsKey('c1'), [
      row('d1', 'unfulfilled'),
      row('d2', 'unfulfilled'),
    ]);

    connection.receive('RedemptionStatusChanged', {
      broadcasterId: 'x',
      redemptionId: 'd1',
      rewardId: 'r1',
      status: 'CANCELED',
      timestamp: '2026-10-15T12:06:00Z',
    });

    const rows = queries.getQueryData<Redemption[]>(redemptionsKey('c1')) ?? [];

    expect(rows.map((entry) => [entry.redemptionId, entry.status])).toEqual([
      ['d1', 'canceled'],
      ['d2', 'unfulfilled'],
    ]);
  });
});

// Each domain that a server service publishes with ConfigChanged.
const domainKeys: [string, Keys[]][] = [
  ['timers', [timersKey]],
  ['event-responses', [eventResponsesKey]],
  ['pipelines', [pipelinesKey]],
  ['music-config', [musicConfigKey]],
  ['sr-config', [musicConfigKey]],
  ['channel-settings', [botStatusKey, connectionsKey]],
  ['features', [botStatusKey]],
  ['webhooks', [connectionsKey]],
  ['moderation-history', [reviewQueueKey, communityListsKey]],
  ['suspicious-users', [reviewQueueKey, communityListsKey, personFlagKey, sharedRestrictionsKey]],
  ['mass-bans', [sharedRestrictionsKey]],
  ['unban-requests', [reviewQueueKey, communityListsKey]],
  ['viewer-reports', [reviewQueueKey, communityListsKey]],
  ['raid-assessments', [reviewQueueKey, communityListsKey]],
  ['economy-config', [currencyConfigKey]],
  ['earning-rules', [earningRulesKey]],
  ['savings-jar', [savingsJarsKey]],
  ['event-journal', [eventJournalKey]],
  ['quotes', [quotesKey]],
  ['games', [gamesKey]],
  ['guest-star', [guestStarKey]],
];

describe('a saved or removed shoutout message refreshes the open profiles', () => {
  it.each(['updated', 'deleted'])(
    'the shoutouts domain (%s) marks the profiles of the joined channel stale only',
    async (action) => {
      const [queries, connection] = await started();

      seed(queries, [viewerProfilesKey, timersKey]);

      connection.receive('ConfigChanged', {
        broadcasterId: 'x',
        domain: 'shoutouts',
        entityId: null,
        action,
      });

      expect(staleFor(queries, [viewerProfilesKey], 'c1')).toEqual([true]);
      expect(staleFor(queries, [viewerProfilesKey], 'other')).toEqual([false]);
      expect(staleFor(queries, [timersKey], 'c1')).toEqual([false]);
    },
  );
});

describe('a chat game that starts, settles or is canceled refreshes only the Games page', () => {
  it('the games domain leaves the other pages of the channel alone', async () => {
    const [queries, connection] = await started();

    seed(queries, [gamesKey, timersKey]);

    connection.receive('ConfigChanged', {
      broadcasterId: 'x',
      domain: 'games',
      entityId: 'session-1',
      action: 'created',
    });

    expect(staleFor(queries, [gamesKey], 'c1')).toEqual([true]);
    expect(staleFor(queries, [timersKey], 'c1')).toEqual([false]);
  });
});

describe('every ConfigChanged domain refreshes its page', () => {
  it.each(domainKeys)(
    'the %s domain marks its keys stale for the joined channel only',
    async (domain, keys) => {
      const [queries, connection] = await started();

      seed(queries, everyKey);

      connection.receive('ConfigChanged', {
        broadcasterId: 'x',
        domain,
        entityId: null,
        action: 'updated',
      });

      expect(staleFor(queries, keys, 'c1')).toEqual(keys.map(() => true));
      expect(staleFor(queries, keys, 'other')).toEqual(keys.map(() => false));
    },
  );

  it.each(['catalog', 'picklists'])(
    'the %s domain has no page key of its own and marks every query of the joined channel stale',
    async (domain) => {
      const [queries, connection] = await started();

      seed(queries, everyKey);

      connection.receive('ConfigChanged', {
        broadcasterId: 'x',
        domain,
        entityId: null,
        action: 'updated',
      });

      expect(staleFor(queries, everyKey, 'c1').every(Boolean)).toBe(true);
      expect(staleFor(queries, everyKey, 'other').some(Boolean)).toBe(false);
    },
  );
});
