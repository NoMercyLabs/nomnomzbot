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

import type { FakeReply } from '../fakeApi';
import { channelPath, get, list, minutesAgo, one } from './shape';

const games = `${channelPath}/games/sessions`;

// The live games the bot ships with: the server's own catalog (DropGame.cs and RaffleGame.cs manifests).
const catalog = [
  {
    gameKey: 'drop_game',
    displayName: 'Drop Game',
    inputKeywords: ['!drop'],
    overlayWidgetKey: 'drop_game',
    minPlayers: 1,
    maxPlayers: 0,
    lobbyWindowSeconds: 90,
    tickIntervalSeconds: null,
    requiresEntryFee: false,
  },
  {
    gameKey: 'raffle',
    displayName: 'Raffle',
    inputKeywords: ['!raffle'],
    overlayWidgetKey: 'raffle',
    minPlayers: 2,
    maxPlayers: 0,
    lobbyWindowSeconds: 90,
    tickIntervalSeconds: null,
    requiresEntryFee: true,
  },
] as const;

type Session = {
  gameType: string;
  status: string;
  participantCount: number;
  startedMinutesAgo: number;
};

const sessions = [
  {
    gameType: 'raffle',
    status: 'resolved',
    participantCount: 9,
    startedMinutesAgo: 60 * 3,
  },
  {
    gameType: 'drop_game',
    status: 'resolved',
    participantCount: 23,
    startedMinutesAgo: 60 * 26,
  },
  {
    gameType: 'raffle',
    status: 'canceled',
    participantCount: 1,
    startedMinutesAgo: 60 * 50,
  },
  {
    gameType: 'drop_game',
    status: 'resolved',
    participantCount: 17,
    startedMinutesAgo: 60 * 74,
  },
] as const satisfies readonly Session[];

function session(entry: Session, index: number) {
  return {
    id: `sample-game-${index}`,
    gameType: entry.gameType,
    status: entry.status,
    participantCount: entry.participantCount,
    startedAt: minutesAgo(entry.startedMinutesAgo),
    joinClosesAt: minutesAgo(entry.startedMinutesAgo - 2),
    resolvedAt: entry.status === 'resolved'
      ? minutesAgo(entry.startedMinutesAgo - 4)
      : null,
    state: null,
    outcome: null,
  } as const satisfies object;
}

// A raffle taking entries right now, so the page shows a game at work with its running count.
const lobby = {
  id: 'sample-game-active',
  gameType: 'raffle',
  status: 'lobby',
  participantCount: 6,
  startedAt: minutesAgo(1),
  joinClosesAt: minutesAgo(-1),
  resolvedAt: null,
  state: null,
  outcome: null,
} as const;

const history = sessions.map(session);

export const gameReplies: FakeReply[] = [
  get(`${games}/catalog`, list(catalog)),
  get(`${games}/active`, one(lobby)),
  get(games, list(history)),
];
