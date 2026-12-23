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

// The capabilities people hold, one row each: taking one back ends every permit for it, so two rows would act as one.
export function capabilityGrants(rows: readonly PersonGrant[]): CapabilityGrant[] {
  const held = rows
    .filter(isCapability)
    .map((row) => [`${row.userId}:${row.capabilityActionKey}`, row] as const);

  return [...new Map(held).values()];
}
