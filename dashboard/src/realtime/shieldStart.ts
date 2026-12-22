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

import type { KeyParts } from '@/lib/array';

import type { HubEventHandler } from './hubEvent';
import type { ChannelEventPayload } from './payloads';

// When shield mode began and who turned it on. The shield read answers on or off only, so only the hub fills this.
export type ShieldStart = { startedAt: string; moderatorName: string };

export const shieldStartKey = (channelId: string | null): KeyParts => ['channels', channelId, 'shield-start'];

// Hubs/Dtos/AlertDtos.cs: ShieldModeBeganAlertDto, camelCase on the wire.
function readShieldStart(data: ChannelEventPayload['data']): ShieldStart | null {
  if (data === null || typeof data !== 'object' || Array.isArray(data))
    return null;

  const { startedAt, moderatorDisplayName } = data;

  if (typeof startedAt !== 'string' || typeof moderatorDisplayName !== 'string')
    return null;

  return { startedAt, moderatorName: moderatorDisplayName };
}

export const shieldStarted = {
  event: 'ChannelEvent',
  handle: ({ queries, channelId }, event) => {
    if (event.type === 'shield_mode_begin') {
      const start = readShieldStart(event.data);

      queries.setQueryData<ShieldStart | null>(shieldStartKey(channelId), start);
    }

    if (event.type === 'shield_mode_end') {
      queries.setQueryData<ShieldStart | null>(shieldStartKey(channelId), null);
    }
  },
} as const satisfies HubEventHandler<ChannelEventPayload>;
