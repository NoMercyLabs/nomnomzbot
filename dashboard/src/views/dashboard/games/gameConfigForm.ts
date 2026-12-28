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

import type { GameConfig } from '@/api/games';
import { gameStandings, type GameStanding } from '@/api/vocabulary';

export type GameConfigSort = 'name' | 'maxBet';

type LimitField = Extract<
  keyof GameConfig,
  | 'minBet' |
  'maxBet' |
  'houseEdgePercent' |
  'winChancePercent' |
  'payoutMultiplier' |
  'maxPlaysPerStream'
>;

// The server fills these two with the standard value of the game when they are saved empty.
export function hasStandardValue(field: LimitField): boolean {
  return field === 'winChancePercent' || field === 'payoutMultiplier';
}

// The odds and the payout take a part of a number; bets and plays are whole.
export function stepOf(field: LimitField): number {
  return field === 'winChancePercent' || field === 'payoutMultiplier'
    ? 0.01
    : 1;
}

// The house edge is stored but no game reads it, so no game offers it.
const readByBetGames = [
  'minBet',
  'maxBet',
  'winChancePercent',
  'payoutMultiplier',
  'maxPlaysPerStream',
] as const satisfies LimitField[];

// The drop game is free to join and the raffle pays out its pot, so they read less than a bet game.
const readByGame = new Map<string, readonly LimitField[]>([
  ['drop_game', ['maxPlaysPerStream']],
  ['raffle', ['minBet', 'maxBet', 'maxPlaysPerStream']],
]);

export function limitFieldsFor(gameType: string): readonly LimitField[] {
  return readByGame.get(gameType) ?? readByBetGames;
}

// The settings of a mini-game as they are typed. An empty limit means no limit.
export type GameConfigForm = Record<LimitField, string> & {
  cooldownSeconds: number;
  permission: GameStanding;
};

export function standingOf(word: string): GameStanding {
  return (
    gameStandings.find((standing) => standing.toLowerCase() === word.toLowerCase()) ?? 'Everyone'
  );
}

export function formOfConfig(config: GameConfig) {
  return {
    minBet: String(config.minBet ?? ''),
    maxBet: String(config.maxBet ?? ''),
    houseEdgePercent: String(config.houseEdgePercent ?? ''),
    winChancePercent: String(config.winChancePercent ?? ''),
    payoutMultiplier: String(config.payoutMultiplier ?? ''),
    maxPlaysPerStream: String(config.maxPlaysPerStream ?? ''),
    cooldownSeconds: Number(config.cooldownSeconds),
    permission: standingOf(config.permission),
  } as const satisfies GameConfigForm;
}

// A number input may hand back a number or a string, so both are read as text first.
function limitOf(value: number | string): number | null {
  const typed = String(value).trim();

  return typed === ''
    ? null
    : Number(typed);
}

export function configOf(form: GameConfigForm, config: GameConfig) {
  return {
    ...config,
    minBet: limitOf(form.minBet),
    maxBet: limitOf(form.maxBet),
    houseEdgePercent: limitOf(form.houseEdgePercent),
    winChancePercent: limitOf(form.winChancePercent),
    payoutMultiplier: limitOf(form.payoutMultiplier),
    maxPlaysPerStream: limitOf(form.maxPlaysPerStream),
    cooldownSeconds: Number.isFinite(form.cooldownSeconds)
      ? form.cooldownSeconds
      : 0,
    permission: form.permission,
  } as const satisfies GameConfig;
}
