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

import type { FakeReply } from '../fakeApi';
import { get, list, minutesAgo, one } from './shape';

// The two presets the bot ships (Presets/HypeRatePreset.cs, Presets/PulsoidPreset.cs).
const presets = [
  {
    key: 'hyperate',
    displayName: 'HypeRate (Heart Rate)',
    sourceKind: 'socket',
    endpointUrl: 'wss://app.hyperate.io/socket/websocket?device=&token=',
    fieldMap: { bpm: '$.payload.hr' },
  },
  {
    key: 'pulsoid',
    displayName: 'Pulsoid (Heart Rate)',
    sourceKind: 'socket',
    endpointUrl: 'wss://dev.pulsoid.net/api/v1/data/real_time?access_token=',
    fieldMap: { bpm: '$.data.heart_rate', measured_at: '$.measured_at' },
  },
] as const;

const feedRows = [
  {
    name: 'charity_drive',
    displayName: 'Charity drive milestones',
    sourceKind: 'push',
    fieldMap: { amount: '$.total', goal: '$.goal' },
    endpointUrl: null,
    pollIntervalSeconds: null,
    inboundUrl: 'https://example.com/hooks/feeds/charity-drive',
    presetKey: null,
    receivedAgo: 38,
  },
  {
    name: 'heart_rate',
    displayName: 'Streamer heart rate',
    sourceKind: 'socket',
    fieldMap: { bpm: '$.payload.hr' },
    endpointUrl: null,
    pollIntervalSeconds: null,
    inboundUrl: null,
    presetKey: 'hyperate',
    receivedAgo: 1,
  },
  {
    name: 'studio_weather',
    displayName: 'Studio weather',
    sourceKind: 'poll',
    fieldMap: { temperature: '$.main.temp', outlook: '$.weather[0].main' },
    endpointUrl: 'https://example.com/api/weather?city=crumbtown',
    pollIntervalSeconds: 300,
    inboundUrl: null,
    presetKey: null,
    receivedAgo: 4,
  },
  {
    name: 'bake_sale',
    displayName: 'Bake sale counter',
    sourceKind: 'poll',
    fieldMap: { sold: '$.sold' },
    endpointUrl: 'https://example.com/api/bake-sale',
    pollIntervalSeconds: 60,
    inboundUrl: null,
    presetKey: null,
    receivedAgo: 2,
  },
] as const;

const feeds = feedRows.map((feed, index) => ({
  id: `sample-feed-${index}`,
  name: feed.name,
  displayName: feed.displayName,
  sourceKind: feed.sourceKind,
  presetKey: feed.presetKey,
  endpointUrl: feed.endpointUrl,
  hasAuthSecret: false,
  fieldMap: feed.fieldMap,
  pollIntervalSeconds: feed.pollIntervalSeconds,
  isEnabled: true,
  lastReceivedAt: minutesAgo(feed.receivedAgo),
  fieldErrors: {},
  inboundUrl: feed.inboundUrl,
}));

export const customFeedReplies: FakeReply[] = [
  get('/api/v1/custom-data-sources', list(feeds)),
  get('/api/v1/custom-data-sources/presets', one(presets)),
];
