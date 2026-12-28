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

// A line as the server gives it, read as a feed line. The server leaves empty fields out, and an older
// server sends no event or redemption at all.
import { oneOf } from '@/lib/array';
import { numberOrNull } from '@/lib/number';
import type { ChatMessagePayload } from '@/realtime/payloads';

import type { ChatLine, ChatLineEvent, ChatLineRedemption } from './chat';
import type { components } from './schema';

type Redemption = ChatLineRedemption['redemption'];

type StoredEvent = components['schemas']['ChatEvent'];
type StoredRedemption = components['schemas']['ChatRedemption'];

export type StoredChatLine = Omit<ChatMessagePayload, 'event' | 'redemption'> & {
  event?: StoredEvent | null;
  redemption?: StoredRedemption | null;
};

const redemptionKinds = [
  'reward',
  'automatic_reward',
  'custom_power_up',
  'power_up',
] as const satisfies readonly Redemption['kind'][];

const costUnits = ['channel_points', 'bits'] as const satisfies readonly Redemption['costUnit'][];

function eventPart(event: StoredEvent | null | undefined) {
  if (!event)
    return {} as const satisfies Partial<ChatLineEvent>;

  return {
    event: {
      type: event.type,
      amount: numberOrNull(event.amount),
      title: event.title ?? null,
      tier: event.tier ?? null,
      months: numberOrNull(event.months),
      amountDisplay: event.amountDisplay ?? null,
      sticker: Boolean(event.imageUrl),
    },
  } as const satisfies Partial<ChatLineEvent>;
}

function redemptionPart(
  redemption: StoredRedemption | null | undefined,
) {
  if (!redemption)
    return {} as const satisfies Partial<ChatLineRedemption>;

  return {
    redemption: {
      title: redemption.title,
      cost: numberOrNull(redemption.cost) ?? 0,
      kind: oneOf(redemptionKinds, redemption.kind) ?? 'reward',
      costUnit: oneOf(costUnits, redemption.costUnit) ?? 'channel_points',
    },
  } as const satisfies Partial<ChatLineRedemption>;
}

export function storedLine({ event, redemption, ...line }: StoredChatLine) {
  return {
    ...line,
    ...eventPart(event),
    ...redemptionPart(redemption),
  } as const satisfies ChatLine;
}

export function storedLines(lines: readonly StoredChatLine[] | null | undefined): ChatLine[] {
  return (lines ?? []).map(storedLine);
}
