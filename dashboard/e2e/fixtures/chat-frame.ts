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

// Test page for e2e/chat-layout.spec.ts: the chat inside the real dashboard frame (header, sidebar or rail,
// bottom bar) on the sample channel, with no sign-in and no bot.
import '@/styles/main.css';
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { createPinia } from 'pinia';
import { createApp, h } from 'vue';
import { createMemoryHistory, createRouter, RouterView } from 'vue-router';

import { chatLineLimit } from '@/api/chat';
import { i18n, startLocale } from '@/i18n';
import { applyAccent, defaultAccent } from '@/lib/accent';
import { dashboardChannelRoutes, dashboardRoutes } from '@/router/dashboard';
import { popoutRoutes } from '@/router/popout';
import { viewerRoutes } from '@/router/viewer';
import { extraReplies, startFakeApi } from '@/views/site/home/preview/fakeApi';

applyAccent(defaultAccent);

// The sample grants no access; without chat:send the page draws no message box.
extraReplies.push({
  method: 'GET',
  path: '/api/v1/channels/*/roles/effective/me',
  body: () => ({
    status: 'success',
    data: {
      heldActionKeys: [
        'chat:read',
        'chat:send',
        // Without it the page is the viewer chat: no search, no mod tools, no dock link.
        'moderation:chat:settings:read',
        // A moderator's full message tray: timeout, ban, delete and profile next to reply.
        'moderation:ban',
        'moderation:delete_message',
        'community:read',
        // The live channels a raid suggests.
        'stream:read',
        // Only for ?problem=: it draws the button that fixes what is missing.
        ...(location.search.includes('problem=')
          ? ['twitch:diagnostics:read']
          : []),
        // Only for ?shield=on or off: it draws the shield button in the header.
        ...(location.search.includes('shield=')
          ? ['moderation:shieldmode:read', 'moderation:shieldmode:write']
          : []),
        // Only for ?raid=held or watched: it draws the raid wave banner above the chat.
        ...(location.search.includes('raid=')
          ? ['moderation:suspicioususer:write']
          : []),
      ],
    },
  }),
});

extraReplies.push({
  method: 'GET',
  path: '/api/v1/channels/*/moderation/raid-waves',
  body: () => ({
    status: 'success',
    data: [{
      id: 'sample-wave',
      provider: 'twitch',
      openedAt: '2026-12-28T20:00:00Z',
      watchOnly: location.search.includes('raid=watched'),
      accounts: Array.from({ length: 24 }, (_, index) => ({
        platformUserId: `${1000 + index}`,
        login: `x7k2m9q4w${index}`,
        sample: 'this channel is a joke and so are you all',
        markedAt: '2026-12-28T20:00:05Z',
      })),
    }],
  }),
});

extraReplies.push({
  method: 'GET',
  path: '/api/v1/channels/*/moderation/shield',
  body: () => ({
    status: 'success',
    data: { enabled: location.search.includes('shield=on') },
  }),
});

// A message with this one fragment; `more` replaces or adds fields of the message.
function messageOf<T extends { text: string }, M extends object>(fragment: T, more?: M) {
  return {
    id: 'only-line',
    channelId: 'sample',
    userId: '1',
    displayName: 'crumb_tv',
    username: 'crumb_tv',
    message: fragment.text,
    fragments: [fragment],
    userType: '',
    badges: [],
    bitsAmount: 0,
    color: null,
    messageType: 'text',
    timestamp: new Date().toISOString(),
    provider: 'twitch',
    kind: 'message',
    ...more,
  };
}

function showLines(lines: object[]): void {
  extraReplies.push({
    method: 'GET',
    path: '/api/v1/channels/*/chat/messages',
    body: () => ({ status: 'success', data: lines }),
  });
}

function showOnly<T extends { text: string }, M extends object>(fragment: T, more?: M): void {
  showLines([messageOf(fragment, more)]);
}

const query = new URLSearchParams(location.search);
const queryClient = new QueryClient();

// ?full shows a chat that holds all the lines it keeps, one every five seconds, some of one word and some of many.
// An `nnz:lines` event with a number lets that many new lines arrive.
if (query.has('full')) {
  let sent = 0;

  const nextLine = (at: number) => {
    sent += 1;

    const text = `line ${sent} `.repeat(1 + sent % 7 * 5).trim();

    return messageOf({ type: 'text', text }, { id: `line-${sent}`, timestamp: new Date(at).toISOString() });
  };

  const opened = Date.now();

  showLines(Array.from({ length: chatLineLimit }, (_, index) =>
    nextLine(opened - (chatLineLimit - index) * 5000)));

  addEventListener('nnz:lines', (event) => {
    const count = (event as CustomEvent<number>).detail;
    const arriving = Array.from({ length: count }, () =>
      nextLine(Date.now()));

    queryClient.setQueriesData<object[]>(
      { predicate: ({ queryKey }) => queryKey.length === 3 && queryKey[2] === 'chat' },
      (feed) => feed && [...feed, ...arriving].slice(-chatLineLimit),
    );
  });
}

// ?picture= shows a link preview, with that address as its picture.
const picture = query.get('picture');

if (picture !== null) {
  const address = 'https://www.dicebear.com/';

  showOnly({
    type: 'link',
    text: address,
    linkUrl: address,
    linkPreview: {
      host: 'www.dicebear.com',
      title: 'DiceBear | Open Source Avatar Generator, Library & API for every kind of project',
      description: 'Free, open source avatar generator with 69 styles. Create SVG profile pictures. '.repeat(12),
      imageUrl: picture,
    },
  });
}

// ?emoteOf= shows a subscriber emote of the channel with that name.
const emoteOf = query.get('emoteOf');

if (emoteOf !== null) {
  const art = 'data:image/svg+xml,<svg xmlns="http://www.w3.org/2000/svg" width="112" height="112"/>';

  showOnly({
    type: 'emote',
    text: 'iamame1Cozy',
    emote: {
      id: 'emotesv2_1',
      code: 'iamame1Cozy',
      format: 'static',
      provider: 'Twitch',
      urls: { 1: art },
      animated: false,
      zeroWidth: false,
      tier: 1,
      owner: {
        id: '2',
        login: emoteOf.toLowerCase(),
        displayName: emoteOf,
      },
    },
  });
}

// ?say= shows one message with those words.
const say = query.get('say');

if (say !== null) {
  showOnly({ type: 'text', text: say }, { displayName: 'TruNoob_Meeper', color: '#F5E642' });
}

// ?song shows a song request that went into the queue; ?refused= gives the code it was refused with.
if (query.has('song')) {
  const refusalCode = query.get('refused');
  const words = refusalCode
    ? 'https://www.youtube.com/watch?v=u0aAMvvw_co'
    : 'i hope you have a christmas';

  showOnly({ type: 'text', text: `!sr ${words}` }, {
    displayName: 'TruNoob_Meeper',
    color: '#F5E642',
    isCommand: true,
    commandOutcome: {
      commandName: 'sr',
      arguments: words,
      succeeded: !refusalCode,
      effects: ['song_request'],
      failure: null,
      pipelineName: null,
      songRequest: {
        queued: !refusalCode,
        refusalCode,
        title: 'I Hope You Have A Christmas',
        artist: 'Landon Tewers',
        provider: query.get('song') || 'spotify',
        position: refusalCode
          ? null
          : 1,
        url: 'https://open.spotify.com/track/abc',
        imageUrl: 'https://i.scdn.co/image/cover',
      },
    },
  });
}

// ?people=N puts that many people in chat, spread over the roles; ?problem= gives why the list cannot be read.
const people = query.get('people');

if (people !== null) {
  const roles = [
    'Moderator',
    'Vip',
    'Artist',
    'Subscriber',
    'Viewer',
  ] as const;

  const roleAt = (at: number): string => {
    if (at === 0)
      return 'Streamer';

    return at === 1
      ? 'Bot'
      : roles[at % roles.length]!;
  };

  const present = Array.from({ length: Number(people) }, (_, at) => ({
    id: `person-${at}`,
    login: `sample_person_${at}`,
    name: at % 7 === 3
      ? `a_rather_long_sample_name_${at}`
      : `sample_${at}`,
    pictureUrl: null,
    color: '#8A2BE2',
    pronouns: at % 4 === 0
      ? 'they/them'
      : null,
    role: roleAt(at),
  }));

  // With a problem Twitch gives nobody, as the service does.
  const listed = query.has('problem')
    ? []
    : present;

  extraReplies.push({
    method: 'GET',
    path: '/api/v1/channels/*/chat/chatters',
    body: () => ({
      status: 'success',
      data: {
        people: listed,
        total: listed.length,
        problem: query.get('problem'),
        platformsWithoutList: query.has('problem')
          ? ['youtube', 'kick']
          : [],
      },
    }),
  });
}

startFakeApi();
await startLocale();

const history = createMemoryHistory();

// ?path= opens another chat on the same frame: the popout window or the viewer chat.
history.replace(query.get('path') ?? '/app/chat');

const router = createRouter({
  history,
  // The sidebar links to the channel-prefixed twins of its pages.
  routes: [
    dashboardRoutes,
    dashboardChannelRoutes,
    popoutRoutes,
    viewerRoutes,
  ],
});
const app = createApp({
  render: () =>
    h(RouterView),
});

app.use(createPinia());
app.use(VueQueryPlugin, { queryClient });
app.use(i18n);
app.use(router);
app.mount('#app');
await router.isReady();

document.body.dataset.ready = 'true';
