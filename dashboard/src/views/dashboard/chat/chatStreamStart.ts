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

import type { ChatLine } from '@/api/chat';
import type { StreamInfo } from '@/api/stream';
import { inOrder } from '@/realtime/chat';
import { closeInTime } from '@/realtime/eventTwins';

// The hard line at the start of the stream, as a line of the feed at the stream's own start time.
export function streamStartLine(startedAt: string, channelId: string): ChatLine {
  return {
    id: `stream-start:${startedAt}`,
    channelId,
    userId: '',
    displayName: '',
    username: '',
    message: '',
    fragments: [],
    userType: 'viewer',
    isSubscriber: false,
    isVip: false,
    isArtist: false,
    isModerator: false,
    isBroadcaster: false,
    isCheer: false,
    isCommand: false,
    badges: [],
    bitsAmount: 0,
    color: null,
    messageType: 'stream_start',
    replyToMessageId: null,
    replyParentMessageBody: null,
    replyParentUserName: null,
    timestamp: startedAt,
    provider: 'twitch',
    streamStart: { startedAt },
  };
}

// The feed with the line of a live stream in its place in time; an offline channel, or a stream with no
// start time, leaves the feed as it is.
export function withStreamStart(
  feed: readonly ChatLine[],
  stream: Pick<StreamInfo, 'isLive' | 'startedAt'> | null | undefined,
  channelId: string,
): readonly ChatLine[] {
  if (!stream?.isLive || !stream.startedAt)
    return feed;

  const start = streamStartLine(stream.startedAt, channelId);

  // The "Stream started" event of this same start would say it twice.
  const others = feed.filter((line) =>
    line.event?.type !== 'stream_online' || !closeInTime(line, start));

  return inOrder(others, start);
}

// The row the view keeps at its top while the stream is young, or undefined when the feed has no such line.
export function streamStartRow(feed: readonly ChatLine[]): number | undefined {
  const row = feed.findIndex((line) =>
    line.streamStart !== undefined);

  return row === -1
    ? undefined
    : row;
}
