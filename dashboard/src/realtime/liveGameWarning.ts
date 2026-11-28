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

import { i18n } from '@/i18n';

import type { ChannelEventPayload } from './payloads';

type BlockedText = string | undefined;

// The reason in the dashboard's language. A code this build does not know shows the server's sentence.
export function blockedStartText(data: ChannelEventPayload['data']): BlockedText {
  if (data === null || typeof data !== 'object' || Array.isArray(data))
    return undefined;

  const { game, code, message } = data;

  if (typeof code === 'string' && typeof game === 'string') {
    const key = `liveGame.startBlocked.${code}`;

    if (i18n.global.te(key, 'en'))
      return i18n.global.t(key, { game });
  }

  return typeof message === 'string' && message.length > 0
    ? message
    : undefined;
}
