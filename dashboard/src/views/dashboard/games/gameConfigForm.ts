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

import type { GameConfig, GameSetting } from '@/api/games';
import { gameStandings, type GameStanding } from '@/api/vocabulary';
import { merge } from '@/lib/array';

export type GameConfigSort = 'name' | 'maxBet';

type LimitField = Extract<
  keyof GameConfig,
  | 'minBet' |
  'maxBet' |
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

export function maximumOf(field: LimitField): number | undefined {
  return field === 'winChancePercent'
    ? 100
    : undefined;
}

const readByBetGames = [
  'minBet',
  'maxBet',
  'winChancePercent',
  'payoutMultiplier',
  'maxPlaysPerStream',
] as const satisfies LimitField[];

// Which row fields a game reads; a game that is not here is a bet game. The settings of its own that a game
// reads come from the server with the row. The house edge is stored but no game reads it.
// The drop game is free to join and the raffle pays out its pot, so they read less than a bet game.
const readByGame = new Map<string, readonly LimitField[]>([
  ['drop_game', ['maxPlaysPerStream']],
  ['raffle', ['minBet', 'maxBet', 'maxPlaysPerStream']],
]);

export function limitFieldsFor(gameType: string): readonly LimitField[] {
  return readByGame.get(gameType) ?? readByBetGames;
}

// The settings of a mini-game as they are typed. An empty limit means no limit; an empty setting of the game
// (NaN for a time, '' for a number) means its default.
export type GameConfigForm = Record<LimitField, string> & {
  cooldownSeconds: number;
  permission: GameStanding;
  seconds: Record<string, number>;
  numbers: Record<string, string>;
};

export function standingOf(word: string): GameStanding {
  return (
    gameStandings.find((standing) => standing.toLowerCase() === word.toLowerCase()) ?? 'Everyone'
  );
}

// A number input may hand back a number or a string, so both are read as text first.
function limitOf(value: number | string): number | null {
  const typed = String(value).trim();

  return typed === ''
    ? null
    : Number(typed);
}

function storedText(config: GameConfig, key: string): string {
  const stored = config.config?.[key];

  return typeof stored === 'number' || typeof stored === 'string'
    ? String(stored)
    : '';
}

function secondsOf(config: GameConfig): Record<string, number> {
  const times = config.settings.filter((setting) => setting.isSeconds);

  return Object.fromEntries(times.map((setting) =>
    [setting.key, limitOf(storedText(config, setting.key)) ?? Number.NaN]));
}

function numbersOf(config: GameConfig): Record<string, string> {
  const numbers = config.settings.filter((setting) => !setting.isSeconds);

  return Object.fromEntries(numbers.map((setting) =>
    [setting.key, storedText(config, setting.key)]));
}

export function formOfConfig(config: GameConfig) {
  return {
    minBet: String(config.minBet ?? ''),
    maxBet: String(config.maxBet ?? ''),
    winChancePercent: String(config.winChancePercent ?? ''),
    payoutMultiplier: String(config.payoutMultiplier ?? ''),
    maxPlaysPerStream: String(config.maxPlaysPerStream ?? ''),
    cooldownSeconds: Number(config.cooldownSeconds),
    permission: standingOf(config.permission),
    seconds: secondsOf(config),
    numbers: numbersOf(config),
  } as const satisfies GameConfigForm;
}

// What a setting of the game holds in the form; null when its box is empty.
function typedSetting(form: GameConfigForm, setting: GameSetting): number | null {
  if (!setting.isSeconds)
    return limitOf(form.numbers[setting.key] ?? '');

  const seconds = form.seconds[setting.key] ?? Number.NaN;

  return Number.isNaN(seconds)
    ? null
    : seconds;
}

// Only a setting the person changed is written, so what was stored before stays as it is. An emptied
// setting leaves the document, which brings its default back.
function documentOf(form: GameConfigForm, config: GameConfig): GameConfig['config'] {
  const before = formOfConfig(config);
  const changed = new Map(
    config.settings
      .filter((setting) => typedSetting(form, setting) !== typedSetting(before, setting))
      .map((setting) => [setting.key, typedSetting(form, setting)]),
  );

  if (changed.size === 0)
    return config.config;

  const kept = Object.entries(config.config ?? {}).filter(([key]) => changed.get(key) !== null);
  const written = [...changed].filter(([, value]) => value !== null);

  return Object.fromEntries(merge(kept, written));
}

export function configOf(form: GameConfigForm, config: GameConfig) {
  return {
    ...config,
    minBet: limitOf(form.minBet),
    maxBet: limitOf(form.maxBet),
    winChancePercent: limitOf(form.winChancePercent),
    payoutMultiplier: limitOf(form.payoutMultiplier),
    maxPlaysPerStream: limitOf(form.maxPlaysPerStream),
    cooldownSeconds: Number.isFinite(form.cooldownSeconds)
      ? form.cooldownSeconds
      : 0,
    permission: form.permission,
    config: documentOf(form, config),
  } as const satisfies GameConfig;
}
