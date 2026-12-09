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

// Test-only page for e2e/stream-player.spec.ts: the Chat page's stream player, as wide as the window.
import '@/styles/main.css';
import { createApp, h } from 'vue';
import { i18n } from '@/i18n';
import StreamPlayer from '@/views/dashboard/chat/components/StreamPlayer.vue';
import en from '@/views/dashboard/chat/i18n/en.json';

i18n.global.mergeLocaleMessage('en', en);

createApp({
  render: () =>
    h(StreamPlayer, {
      login: 'some_streamer',
      title: 'Some stream',
      live: true,
      offlineLabel: 'Offline',
    }),
})
  .use(i18n)
  .mount('#app');
