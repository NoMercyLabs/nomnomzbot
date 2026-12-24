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
import { channelPath, get, minutesAgo, one } from './shape';

const obs = `${channelPath}/obs`;
const onAir = 'Coding';

// OBS is the streamer's own program, so its scenes, sources and sound are sample.
const scenes = ['Starting Soon', onAir, 'Gaming', 'Just Chatting', 'Be Right Back', 'Ending'].map((name) => ({
  name,
  isCurrent: name === onAir,
}));

const hidden = new Set<string>(['Raid Recap']);

const sceneItems = [
  'Drop Game',
  'Event Ticker',
  'Now Playing',
  'Chat Box',
  'Lucky Feather',
  'Raid Recap',
  'Webcam',
  'Code Editor',
].map((sourceName, index) => ({
  sceneItemId: index + 1,
  sourceName,
  enabled: !hidden.has(sourceName),
  locked: sourceName === 'Code Editor',
}));

const inputs = [
  {
    name: 'Microphone',
    kind: 'wasapi_input_capture',
    muted: false,
    volumeDb: -3.2,
  },
  {
    name: 'Desktop Audio',
    kind: 'wasapi_output_capture',
    muted: false,
    volumeDb: -14.5,
  },
  {
    name: 'Bot Audio',
    kind: 'browser_source',
    muted: false,
    volumeDb: -8,
  },
  {
    name: 'Music Player',
    kind: 'browser_source',
    muted: false,
    volumeDb: -21,
  },
  {
    name: 'Discord',
    kind: 'wasapi_process_output_capture',
    muted: true,
    volumeDb: -10,
  },
];

const liveFor = '02:14:07.000';
const frames = 483_000;

export const obsReplies: FakeReply[] = [
  get(`${obs}/connection`, one({
    mode: 'bridge',
    host: null,
    port: null,
    hasPassword: true,
    hasBridgeToken: true,
    eventSubscriptionsMask: 0,
    isEnabled: true,
    lastConnectedAt: minutesAgo(140),
    lastError: null,
    eventKinds: [],
  })),
  get(`${obs}/bridge/status`, one({
    instanceCount: 1,
    hasLeader: true,
    leaderSince: minutesAgo(140),
  })),
  get(`${obs}/bridge/setup`, one({ bridgeUrl: '' })),
  get(`${obs}/probe`, one({
    connected: true,
    errorCode: null,
    error: null,
  })),
  get(`${obs}/state`, one({
    currentScene: onAir,
    streaming: true,
    recording: true,
    recordPaused: false,
    replayBufferActive: true,
    recordTimecode: liveFor,
    streamTimecode: liveFor,
  })),
  // The page reads the bitrate from the bytes sent between two reads: 750 bytes per millisecond is 6000 kbps.
  get(`${obs}/stats`, () =>
    one({
      cpuUsage: 4.1,
      memoryUsage: 812,
      activeFps: 60,
      targetFps: 60,
      renderTotalFrames: frames,
      renderSkippedFrames: 0,
      outputTotalFrames: frames,
      outputSkippedFrames: 0,
      streamActive: true,
      streamReconnecting: false,
      streamCongestion: 0,
      streamBytes: Date.now() * 750,
      streamTotalFrames: frames,
      streamSkippedFrames: 0,
      streamTimecode: liveFor,
      recordActive: true,
      recordPaused: false,
      recordBytes: 9_800_000_000,
      recordTimecode: liveFor,
    })),
  get(`${obs}/scenes`, one(scenes)),
  get(`${obs}/scene-items`, one(sceneItems)),
  get(`${obs}/source-filters`, one([])),
  get(`${obs}/inputs`, one(inputs)),
  get(`${obs}/studio-mode`, one({ enabled: false })),
  get(`${obs}/virtual-cam/status`, one({ outputActive: false })),
  get(`${obs}/scene-transitions`, one([{ name: 'Fade', isCurrent: true }])),
  get(`${obs}/overlays/stream-state`, one(null)),
];
