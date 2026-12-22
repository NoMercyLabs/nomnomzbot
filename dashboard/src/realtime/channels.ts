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

import { toast } from 'vue-sonner';

import { myChannelsQuery, type ChannelSummary } from '@/api/channels';
import { rememberCommandOutcome } from '@/api/commandOutcomes';
import { commandsKey, type CommandListItem } from '@/api/commands';
import { shieldKey } from '@/api/shield';
import { streamHistoryKey, streamInfoKey, type StreamInfo } from '@/api/stream';

import type { HubEventHandler } from './hubEvent';
import { blockedStartText } from './liveGameWarning';
import type {
  ChannelEventPayload,
  CommandExecutedPayload,
  StreamInfoChangedPayload,
  StreamStatusPayload,
} from './payloads';

function bare(name: string): string {
  const unprefixed = name.startsWith('!')
    ? name.slice(1)
    : name;

  return unprefixed.toLowerCase();
}

// The payloads carry no ULID channel id, so each handler writes for the channel this connection joined.
export const channelHandlers: [
  HubEventHandler<StreamStatusPayload>,
  HubEventHandler<ChannelEventPayload>,
  HubEventHandler<CommandExecutedPayload>,
  HubEventHandler<StreamInfoChangedPayload>,
] = [
  {
    event: 'StreamStatusChanged',
    handle: ({ queries, channelId }, status) => {
      queries.setQueryData<ChannelSummary[]>(myChannelsQuery.queryKey, (rows) =>
        rows?.map((row) =>
          row.id === channelId
            ? { ...row, isLive: status.isLive }
            : row),
      );

      // Going offline carries no title or category, so the page keeps the ones it shows.
      queries.setQueryData<StreamInfo>(streamInfoKey(channelId), (info) =>
        info
          ? {
              ...info,
              isLive: status.isLive,
              startedAt: status.startedAt,
              title: status.title ?? info.title,
              gameName: status.gameName ?? info.gameName,
            }
          : info,
      );

      void queries.invalidateQueries({ queryKey: streamHistoryKey(channelId) });
    },
  },
  {
    event: 'ChannelEvent',
    handle: ({ queries, channelId }, event) => {
      if (event.type === 'shield_mode_begin') {
        queries.setQueryData<boolean>(shieldKey(channelId), true);
      }

      if (event.type === 'shield_mode_end') {
        queries.setQueryData<boolean>(shieldKey(channelId), false);
      }

      // The server throttles this (once per channel, game and reason per window), so every push is shown.
      if (event.type === 'live-game.start-blocked') {
        const text = blockedStartText(event.data);

        if (text !== undefined) {
          toast.warning(text);
        }
      }
    },
  },
  {
    event: 'CommandExecuted',
    handle: ({ queries, channelId }, run) => {
      rememberCommandOutcome(queries, channelId, run);

      if (!run.succeeded) return;

      queries.setQueryData<CommandListItem[]>(commandsKey(channelId), (rows) =>
        rows?.map((row) =>
          bare(row.name) === bare(run.commandName)
            ? { ...row, useCount: Number(row.useCount) + 1 }
            : row,
        ),
      );
    },
  },
  {
    event: 'StreamInfoChanged',
    handle: ({ queries, channelId }, change) => {
      queries.setQueryData<StreamInfo>(streamInfoKey(channelId), (info) =>
        info
          ? {
              ...info,
              title: change.title,
              gameName: change.gameName,
            }
          : info,
      );
    },
  },
];
