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

import { lockdownKey } from '@/api/lockdown';

import type { HubEventHandler } from './hubEvent';
import type { ChannelEventPayload } from './payloads';

// Hubs/Broadcasters/LockdownBroadcastHandlers.cs: the four pushes a lockdown window sends.
const lockdownEvents = new Set<string>([
  'lockdown_engaged',
  'lockdown_extended',
  'lockdown_restored',
  'lockdown_restore_failed',
]);

// Any change to a lockdown window reads the windows again, so every open chat shows it at once.
export const lockdownChanged = {
  event: 'ChannelEvent',
  handle: ({ queries, channelId }, event) => {
    if (!lockdownEvents.has(event.type)) return;

    void queries.invalidateQueries({ queryKey: lockdownKey(channelId) });
  },
} as const satisfies HubEventHandler<ChannelEventPayload>;
