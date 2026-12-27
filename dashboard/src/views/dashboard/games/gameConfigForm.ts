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

export const limitFields = [
  'minBet',
  'maxBet',
  'houseEdgePercent',
  'winChancePercent',
  'payoutMultiplier',
  'maxPlaysPerStream',
] as const satisfies (keyof GameConfig)[];

type LimitField = (typeof limitFields)[number];

// The server fills these two with the standard value of the game when they are saved empty.
export function hasStandardValue(field: LimitField): boolean {
  return field === 'winChancePercent' || field === 'payoutMultiplier';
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
