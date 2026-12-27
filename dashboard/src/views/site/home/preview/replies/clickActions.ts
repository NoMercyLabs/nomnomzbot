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

import { sampleAddress } from '@/lib/oauthPopup';

import type { FakeReply, Json } from '../fakeApi';
import { sampleChannel } from '../sampleChannel';
import { channelPath, get, one } from './shape';

// A button whose answer the page reads: a test that ran, a sign-in page that opens. The generic "saved" answer
// of the sample has none of these fields.
export function post(path: string, body: (url: URL) => object) {
  return {
    method: 'POST',
    path,
    body: (url: URL): Json => one(body(url)) as Json,
  } as const satisfies FakeReply;
}

// The segment before the last one: the event type of …/event-responses/{eventType}/test.
function eventTypeOf(url: URL): string {
  return decodeURIComponent(url.pathname.split('/').at(-2) ?? '');
}

const greeting = 'Welcome in, daisy_plays! Grab a seat and say hi to chat.';

export const clickActionReplies: FakeReply[] = [
  post(`${channelPath}/event-responses/*/test`, (url) => ({
    eventType: eventTypeOf(url),
    variables: {
      user: 'daisy_plays',
      channel: sampleChannel.handle,
    },
    chatLine: greeting,
    ttsText: null,
    alerts: [],
    pipelineSteps: [
      {
        index: 0,
        actionType: 'send_chat_message',
        succeeded: true,
        errorMessage: null,
        output: greeting,
      },
    ],
    chatMessagesSent: 1,
    ttsQueued: 0,
    overlaysShown: 0,
    warnings: [],
    speechLines: [],
  })),
  post('/api/v1/code-scripts/*/test-run', () => ({
    success: true,
    error: null,
    durationMs: 14,
    hostCallCount: 2,
    capturedEffects: [
      {
        name: 'chat.send',
        argsPreview: '"Today\'s lucky number is 42. Guess it in chat!"',
      },
    ],
    chatOutput: ['Today\'s lucky number is 42. Guess it in chat!'],
    log: ['Dry run: nothing was sent to the channel.'],
    variablesSet: {},
    console: [],
    timeline: [],
    mode: 'dry',
    warnings: [],
  })),
  post(`${channelPath}/integrations/*/connect`, () => ({
    authorizeUrl: sampleAddress,
    state: 'sample-state',
  })),
  // The own-bot sign-in shows a code and waits; the sample never approves it, so the page keeps waiting.
  post('/api/v1/auth/twitch/channels/*/bot/device', () => ({
    deviceCode: 'sample-device-code',
    userCode: 'SAMPLE42',
    verificationUri: 'https://www.twitch.tv/activate',
    interval: 5,
    expiresIn: 600,
  })),
  post('/api/v1/auth/twitch/channels/*/bot/device/poll', () => ({
    status: 'pending',
    bot: null,
  })),
  get(`${channelPath}/bot/connect`, one({
    authorizeUrl: sampleAddress,
    state: 'sample-state',
  })),
];
