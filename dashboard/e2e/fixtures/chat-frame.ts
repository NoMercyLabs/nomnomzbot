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
      ],
    },
  }),
});

// ?picture= puts one message with a link preview in the chat, with that address as its picture.
const picture = new URLSearchParams(location.search).get('picture');

if (picture !== null) {
  const address = 'https://www.dicebear.com/';

  extraReplies.push({
    method: 'GET',
    path: '/api/v1/channels/*/chat/messages',
    body: () => ({
      status: 'success',
      data: [
        {
          id: 'link-line',
          channelId: 'sample',
          userId: '1',
          displayName: 'crumb_tv',
          username: 'crumb_tv',
          message: address,
          fragments: [
            {
              type: 'link',
              text: address,
              linkUrl: address,
              linkPreview: {
                host: 'www.dicebear.com',
                title: 'DiceBear | Open Source Avatar Generator, Library & API for every kind of project',
                description: 'Free, open source avatar generator with 69 styles. Create SVG profile pictures. '.repeat(12),
                imageUrl: picture,
              },
            },
          ],
          userType: '',
          badges: [],
          bitsAmount: 0,
          color: null,
          messageType: 'text',
          timestamp: new Date().toISOString(),
          provider: 'twitch',
          kind: 'message',
        },
      ],
    }),
  });
}

startFakeApi();
await startLocale();

const history = createMemoryHistory();

// ?path= opens another chat on the same frame: the popout window or the viewer chat.
history.replace(new URLSearchParams(location.search).get('path') ?? '/app/chat');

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
app.use(VueQueryPlugin, { queryClient: new QueryClient() });
app.use(i18n);
app.use(router);
app.mount('#app');
await router.isReady();

document.body.dataset.ready = 'true';
