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

import type { PersonGrant } from '@/api/permissions';

export type CapabilityGrant = PersonGrant & { capabilityActionKey: string };

const isCapability = (row: PersonGrant): row is CapabilityGrant =>
  Boolean(row.capabilityActionKey);

// A grant without an end outlasts every date.
const endsAt = (row: PersonGrant): number =>
  row.expiresAt
    ? Date.parse(row.expiresAt)
    : Number.POSITIVE_INFINITY;

// The capabilities people hold, one row each: taking one back ends every permit for it, so two rows
// would act as one. The row kept is the one that lasts longest.
export function capabilityGrants(rows: readonly PersonGrant[]): CapabilityGrant[] {
  const held = new Map<string, CapabilityGrant>();

  for (const row of rows.filter(isCapability)) {
    const key = `${row.userId}:${row.capabilityActionKey}`;
    const kept = held.get(key);

    if (kept === undefined || endsAt(row) > endsAt(kept)) {
      held.set(key, row);
    }
  }

  return [...held.values()];
}
