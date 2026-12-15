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

import { sortedByText } from '@/lib/order';

// The events the fire bar lists (server preview.js listedEventTypes, applyFireSearch): only what the widget
// listens to, sorted, narrowed by a plain case-insensitive text match.

export function listedEvents(subscribed: readonly string[]): string[] {
  return sortedByText(subscribed, (name) => name);
}

export function matchingEvents(events: readonly string[], search: string): string[] {
  const query = search.trim().toLowerCase();

  return events.filter((type) => type.toLowerCase().includes(query));
}
