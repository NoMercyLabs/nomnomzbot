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

// What the message box needs beyond the sample: a send that is accepted, and the two chats chosen in the
// address (?chat=viewer for the viewer chat, ?bot for a broadcaster who may send as the bot). Imported before
// the frame, so these answers win.
import { extraReplies } from '@/views/site/home/preview/fakeApi';
import { list } from '@/views/site/home/preview/replies/shape';
import { sampleReplies } from '@/views/site/home/preview/sampleReplies';

const asked = new URLSearchParams(location.search);

extraReplies.push({
  method: 'POST',
  path: '/api/v1/channels/*/chat/messages',
  body: () => ({ status: 'success', data: { messageId: crypto.randomUUID() } }),
});

extraReplies.push({
  method: 'GET',
  path: '/api/v1/channels/*/viewer/me/commands',
  body: () => list([
    {
      name: 'hug',
      aliases: [],
      arguments: [{
        kind: 'user',
        name: 'user',
        required: null,
        options: [],
      }],
    },
    {
      name: 'sr',
      aliases: [],
      arguments: [{
        kind: 'text',
        name: 'song',
        required: true,
        options: [],
      }],
    },
  ]),
});

if (asked.has('bot')) {
  extraReplies.push({
    method: 'GET',
    path: '/api/v1/channels/*/chat/sender-options',
    body: () => ({ status: 'success', data: { canSendAsBot: true } }),
  });
}

if (asked.get('chat') === 'viewer') {
  // The viewer chat reads the same sample lines through its own addresses.
  const history = sampleReplies.find((reply) =>
    reply.method === 'GET' && reply.path.endsWith('/chat/messages'))!;

  extraReplies.push({
    method: 'GET',
    path: '/api/v1/channels/*/chat/viewer/messages',
    body: history.body,
  }, {
    method: 'GET',
    path: '/api/v1/channels/*/chat/viewer/emotes',
    body: () => ({ status: 'success', data: [] }),
  });

  extraReplies.push({
    method: 'GET',
    path: '/api/v1/channels/*/roles/effective/me',
    body: () => ({
      status: 'success',
      data: { heldActionKeys: ['chat:viewer:send', 'chat:viewer:read'] },
    }),
  });

  // Under the viewer frame the channel is found by its name.
  extraReplies.push({
    method: 'GET',
    path: '/api/v1/public/sr/by-channel/*',
    body: () => ({
      status: 'success',
      data: {
        broadcasterId: '01J0000000000000000000000',
        channelName: 'crumb_tv',
        isAcceptingRequests: false,
        enabledProviders: [],
      },
    }),
  });
}
