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

// The hard line of the stream start and the "Stream started" event tell the same thing: the feed shows one.
import { describe, expect, it } from 'vitest';

import type { ChatLine } from '@/api/chat';
import { channelEventLine } from '@/realtime/channelEventLines';

import { withStreamStart } from '../chatStreamStart';

const startedAt = '2026-12-23T20:00:00Z';

function streamOnline(timestamp: string): ChatLine {
  const line = channelEventLine({
    type: 'stream_online',
    broadcasterId: 'c1',
    userId: null,
    userDisplayName: null,
    data: { title: 'Late night coding' },
    timestamp,
  });

  if (!line)
    throw new Error('stream_online draws no line');

  return line;
}

const starts = (feed: readonly ChatLine[]): number =>
  feed.filter((line) =>
    line.streamStart).length;

describe('the start of the stream in the feed', () => {
  const near = streamOnline('2026-12-23T20:01:30Z');

  it('shows the hard line and drops the event line of the same start', () => {
    const feed = withStreamStart([near], { isLive: true, startedAt }, 'c1');

    expect(feed).toHaveLength(1);
    expect(starts(feed)).toBe(1);
  });

  it('keeps the event line of an earlier stream', () => {
    const earlier = streamOnline('2026-12-23T19:57:00Z');
    const feed = withStreamStart([earlier], { isLive: true, startedAt }, 'c1');

    expect(feed).toContain(earlier);
    expect(feed).toHaveLength(2);
  });

  it.each([
    ['the channel is offline', { isLive: false, startedAt }],
    ['the hard line is switched off, so no stream is read', null],
  ])('keeps the event line when %s', (_name, stream) => {
    expect(withStreamStart([near], stream, 'c1')).toEqual([near]);
  });
});
