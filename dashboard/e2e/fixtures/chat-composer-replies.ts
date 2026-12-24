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
    {
      name: 'raid',
      aliases: [],
      arguments: [{
        kind: 'channel',
        name: 'channel',
        required: null,
        options: [],
      }],
    },
    // A channel has many commands: far more than the list shows at once.
    ...Array.from({ length: 30 }, (_, at) => ({
      name: `extra${at + 10}`,
      aliases: [],
      arguments: [],
    })),
  ]),
});

// The channels that are live and match "crumb": one with the longest name and category, one without a picture.
extraReplies.push({
  method: 'GET',
  path: '/api/v1/channels/*/stream/channels',
  body: (url) => list([
    {
      id: '71',
      login: 'crumb_and_the_long_name_25',
      displayName: 'Crumb_And_The_Long_Name25',
      thumbnailUrl: '/pwa-192x192.png',
      gameName: 'Software and Game Development with a long category name',
      viewerCount: 12345,
    },
    {
      id: '72',
      login: 'crumbly',
      displayName: 'Crumbly',
      thumbnailUrl: null,
      gameName: 'Art',
      viewerCount: 1,
    },
    {
      id: '73',
      login: 'crumbless',
      displayName: 'Crumbless',
      thumbnailUrl: null,
      gameName: null,
      viewerCount: null,
    },
  ].filter(({ login }) =>
    login.includes(url.searchParams.get('query') ?? ''))),
});

// ?crowd: a full feed of long lines, short endings and commands, for a moderator who also opens Commands.
if (asked.has('crowd')) {
  const sayings = [
    'this one is a rather long line that fills its row on a phone and on a wide desktop, because it goes on about the stream, the game, the music, the weather and everything else that anybody could ever want to talk about in one single message of a chat',
    'the crowd never saw it coming, that one last jump was all mine',
    'crumb_tv casts Spank of Embarrassment on a friend. A flock of laughing fairies appears.',
    '!sr https://www.youtube.com/watch?v=dQw4w9WgXcQ and then some more words for a second row',
    'ok',
  ];

  extraReplies.push({
    method: 'GET',
    path: '/api/v1/channels/*/chat/messages',
    body: () => ({
      status: 'success',
      data: Array.from({ length: 24 }, (_, at) => ({
        id: `crowd-${at}`,
        channelId: 'sample',
        userId: String(at % 5),
        displayName: `crumb_${at % 5}`,
        username: `crumb_${at % 5}`,
        message: sayings[at % sayings.length],
        fragments: [{ type: 'text', text: sayings[at % sayings.length] }],
        userType: '',
        badges: [],
        bitsAmount: 0,
        color: null,
        messageType: 'text',
        isCommand: sayings[at % sayings.length]!.startsWith('!'),
        timestamp: new Date(Date.now() - (24 - at) * 60_000).toISOString(),
        provider: 'twitch',
        kind: 'message',
      })),
    }),
  });
}

if (asked.has('crowd') && asked.get('chat') !== 'viewer') {
  extraReplies.push({
    method: 'GET',
    path: '/api/v1/channels/*/roles/effective/me',
    body: () => ({
      status: 'success',
      data: {
        heldActionKeys: [
          'chat:read',
          'chat:send',
          'commands:read',
          'community:read',
          'moderation:ban',
          'moderation:chat:settings:read',
          'moderation:delete_message',
          'moderation:shieldmode:read',
          'moderation:shieldmode:write',
          'timers:read',
        ],
      },
    }),
  });
}

// ?shield: Shield Mode is on, so the chat wears its red frame and alarm bar.
if (asked.has('shield')) {
  extraReplies.push({
    method: 'GET',
    path: '/api/v1/channels/*/moderation/shield',
    body: () => ({ status: 'success', data: { enabled: true } }),
  });
}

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
