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

// The server sends codes (AdDecisionCodes, the reasons of AdPolicyDecider and the Twitch error codes).
// Each one becomes the key of a sentence under dashboard.settings.adScheduler.status.

const root = 'dashboard.settings.adScheduler.status';

const outcomes = {
  snoozed: 'snoozed',
  started: 'started',
  target_started: 'targetStarted',
  busy_limit_reached: 'busyLimitReached',
  no_snooze_left: 'noSnoozeLeft',
  held_off: 'heldOff',
} as const satisfies Record<string, string>;

type Reason = { pattern: RegExp; key: string };

const reasons = [
  { pattern: /^hold_off_raid:(\d+)$/, key: 'raid' },
  { pattern: /^hold_off_hype_train:(\d+)$/, key: 'hypeTrain' },
  { pattern: /^hold_off_sub_burst:(\d+)$/, key: 'subBurst' },
  { pattern: /^hold_off_goal:(\d+)$/, key: 'goal' },
  { pattern: /^busy_chat:(\d+)$/, key: 'busyChat' },
  { pattern: /^quiet_chat:(\d+)$/, key: 'quietChat' },
  { pattern: /^target:(\d+)_per_hour$/, key: 'target' },
] as const satisfies readonly Reason[];

// Codes that only a new Twitch sign-in can fix.
const signInCodes = new Set([
  'missing_scope',
  'no_token',
  'unauthorized',
  'forbidden',
]);

export type Sentence = { key: string; count: number };

export function outcomeKey(code: string): string {
  const known: Record<string, string> = outcomes;

  return `${root}.outcome.${known[code] ?? 'other'}`;
}

// Nothing for a reason this dashboard does not know: the outcome alone is then shown.
export function reasonSentence(reason: string | null | undefined): Sentence | undefined {
  for (const { pattern, key } of reasons) {
    const match = pattern.exec(reason ?? '');

    if (match)
      return { key: `${root}.reason.${key}`, count: Number(match[1]) };
  }

  return undefined;
}

export function errorKey(code: string): string {
  const kind = signInCodes.has(code)
    ? 'reconnect'
    : 'retry';

  return `${root}.error.${kind}`;
}
