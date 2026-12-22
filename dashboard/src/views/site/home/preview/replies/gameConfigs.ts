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
import { channelPath, get, one } from './shape';

type Game = {
  gameType: string;
  category: 'Gambling' | 'Minigame';
  isEnabled: boolean;
  winChancePercent: number | null;
  houseEdgePercent: number | null;
  payoutMultiplier: number | null;
};

// The bot's own game catalog, in the order it lists it. A gambling game never cools down faster than 5 minutes.
const gamblingCooldownFloorSeconds = 300;

const games = [
  {
    gameType: 'coinflip',
    category: 'Gambling',
    isEnabled: false,
    winChancePercent: 50,
    houseEdgePercent: 5,
    payoutMultiplier: 1.9,
  },
  {
    gameType: 'dice',
    category: 'Gambling',
    isEnabled: false,
    winChancePercent: 50,
    houseEdgePercent: 5,
    payoutMultiplier: 1.9,
  },
  {
    gameType: 'drop_game',
    category: 'Minigame',
    isEnabled: true,
    winChancePercent: null,
    houseEdgePercent: null,
    payoutMultiplier: 2,
  },
  {
    gameType: 'duel',
    category: 'Minigame',
    isEnabled: false,
    winChancePercent: null,
    houseEdgePercent: null,
    payoutMultiplier: null,
  },
  {
    gameType: 'raffle',
    category: 'Gambling',
    isEnabled: false,
    winChancePercent: null,
    houseEdgePercent: null,
    payoutMultiplier: null,
  },
  {
    gameType: 'slots',
    category: 'Gambling',
    isEnabled: false,
    winChancePercent: 30,
    houseEdgePercent: 20,
    payoutMultiplier: 2.5,
  },
] as const satisfies readonly Game[];

const configs = games.map((game) => {
  const floor = game.category === 'Gambling'
    ? gamblingCooldownFloorSeconds
    : 0;

  return {
    ...game,
    id: `sample-game-${game.gameType}`,
    requires18Plus: false,
    minBet: null,
    maxBet: null,
    maxPlaysPerStream: null,
    cooldownSeconds: floor,
    cooldownFloorSeconds: floor,
    permission: 'Everyone',
    config: null,
  };
});

export const gameConfigReplies: FakeReply[] = [
  get(`${channelPath}/economy/games`, one(configs)),
];
