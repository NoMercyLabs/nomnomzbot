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

import { ttsHistoryKey, type TtsHistoryEntry } from '@/api/tts';

import type { HubEventHandler } from './hubEvent';

// TtsSpokenBroadcastHandler.cs: a line was spoken and recorded. The history lists it on its next read, so the
// panel shows the line with the requester's name and color, which the push does not carry.
export const ttsHandlers: [HubEventHandler<TtsHistoryEntry>] = [
  {
    event: 'TtsUtteranceSpoken',
    handle: ({ queries, channelId }) => {
      void queries.invalidateQueries({ queryKey: ttsHistoryKey(channelId) });
    },
  },
];
