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

import type { BillingTier } from '@/api/adminBilling';
import { merge } from '@/lib/array';

type TierLimit = BillingTier['limits'][number];

// A limit as the form holds it: the value stays what was typed, so an emptied field never reads as 0.
export type LimitRow = {
  limitKey: string;
  typed: string | number;
};

export type LimitChange =
  | {
    kind: 'added';
    limitKey: string;
    to: number;
  } |
  {
    kind: 'changed';
    limitKey: string;
    from: number;
    to: number;
  } |
  {
    kind: 'removed';
    limitKey: string;
    from: number;
  };

// The server reads -1 as "no limit".
export const NO_LIMIT = -1;

// A whole number of at least `least`, or null for anything else, an empty field included.
export function wholeNumber(typed: string | number, least: number): number | null {
  const text = String(typed).trim();
  const value = Number(text);

  return text !== '' && Number.isSafeInteger(value) && value >= least
    ? value
    : null;
}

export function limitRows(limits: readonly TierLimit[]): LimitRow[] {
  return limits.map(({ limitKey, limitValue }) => ({ limitKey, typed: String(limitValue) }));
}

// The limits to send, or null while one of them holds no valid number.
export function limitsOf(rows: readonly LimitRow[]) {
  const limits = rows.flatMap(({ limitKey, typed }) => {
    const limitValue = wholeNumber(typed, NO_LIMIT);

    return limitValue === null
      ? []
      : [{ limitKey, limitValue }];
  });

  return limits.length === rows.length
    ? limits
    : null;
}

// What a save does to the limits of a tier: the changed and new ones, then the removed ones.
export function limitChanges(
  before: readonly TierLimit[],
  after: readonly TierLimit[],
): readonly LimitChange[] {
  const old = new Map(before.map((limit) => [limit.limitKey, Number(limit.limitValue)]));
  const kept = new Set(after.map((limit) => limit.limitKey));

  const written = after.flatMap<LimitChange>(({ limitKey, limitValue }) => {
    const from = old.get(limitKey);
    const to = Number(limitValue);

    if (from === undefined)
      return [{
        kind: 'added',
        limitKey,
        to,
      }] as const satisfies readonly LimitChange[];

    return from === to
      ? [] as const satisfies readonly LimitChange[]
      : [{
        kind: 'changed',
        limitKey,
        from,
        to,
      }] as const satisfies readonly LimitChange[];
  });
  const removed = [...old]
    .filter(([limitKey]) => !kept.has(limitKey))
    .map(([limitKey, from]) => ({
      kind: 'removed',
      limitKey,
      from,
    }) as const satisfies LimitChange);

  return merge(written, removed);
}
