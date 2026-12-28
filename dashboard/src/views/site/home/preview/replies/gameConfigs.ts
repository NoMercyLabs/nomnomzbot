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

// What the live games read from their own settings, as the bot reports them.
const roundSeconds = {
  key: 'round_s',
  minimum: 1,
  maximum: 3600,
  default: 90,
  isSeconds: true,
} as const;

const settingsOf = new Map<string, readonly object[]>([
  [
    'drop_game',
    [
      roundSeconds,
      {
        key: 'restart_cooldown_s',
        minimum: 0,
        maximum: 3600,
        default: 30,
        isSeconds: true,
      },
      {
        key: 'win_radius',
        minimum: 1,
        maximum: 100,
        default: 10,
        isSeconds: false,
      },
      {
        key: 'spread',
        minimum: 10,
        maximum: 100,
        default: 50,
        isSeconds: false,
      },
    ],
  ],
  ['raffle', [roundSeconds]],
]);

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
    settings: settingsOf.get(game.gameType) ?? [],
  };
});

export const gameConfigReplies: FakeReply[] = [
  get(`${channelPath}/economy/games`, one(configs)),
];
