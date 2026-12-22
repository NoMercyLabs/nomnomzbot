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

import { adScheduleKey } from '@/api/stream';
import type { KeyParts } from '@/lib/array';

import type { HubEventHandler } from './hubEvent';
import type { ChannelEventPayload } from './payloads';

// The ad break that started last: when it began (epoch ms) and how long it runs. Only the hub fills it;
// no endpoint reads it, so the cache holds it while the page is open.
export type AdBreak = { startedAt: number; durationSeconds: number };

export const adBreakKey = (channelId: string | null): KeyParts => ['channels', channelId, 'ad-break'];

// Hubs/Dtos/AlertDtos.cs: AdBreakBeganAlertDto, camelCase on the wire.
function readAdBreak(data: ChannelEventPayload['data']): AdBreak | null {
  if (data === null || typeof data !== 'object' || Array.isArray(data))
    return null;

  const { startedAt, durationSeconds } = data;

  if (typeof startedAt !== 'string' || typeof durationSeconds !== 'number')
    return null;

  return {
    startedAt: Date.parse(startedAt),
    durationSeconds,
  };
}

// A started ad break is kept for the chat status strip, and the schedule is read again: Twitch moves the next ad.
export const adBreakBegan = {
  event: 'ChannelEvent',
  handle: ({ queries, channelId }, event) => {
    if (event.type !== 'ad_break_begin') return;

    const adBreak = readAdBreak(event.data);

    if (adBreak === null) return;

    queries.setQueryData<AdBreak>(adBreakKey(channelId), adBreak);
    void queries.invalidateQueries({ queryKey: adScheduleKey(channelId) });
  },
} as const satisfies HubEventHandler<ChannelEventPayload>;
