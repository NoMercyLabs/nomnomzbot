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

// Test page for e2e/bot-guide.spec.ts: the real dashboard pages for a streamer who just signed in for the first
// time and is not live. A small bot in memory holds who speaks, and answers the guide as the server does.
import '@/styles/main.css';
import { effectScope } from 'vue';

import { client } from '@/api/client';
import type { BotSetup } from '@/api/whiteLabelBot';
import { startLocale } from '@/i18n';
import { useBotGuideOpener } from '@/layouts/dashboard/useBotGuideOpener';
import { applyAccent, defaultAccent } from '@/lib/accent';
import { startFakeApi } from '@/views/site/home/preview/fakeApi';
import { createPreviewApp } from '@/views/site/home/preview/previewApp';
import { sampleChannelId } from '@/views/site/home/preview/replies/shape';

declare global {
  interface Window {
    botGuide: {
      // Every write that reached the bot, as "POST /path {body}".
      sent: string[];
      // What the next poll of the bot's sign-in answers: a status, or the code of a refusal.
      poll: string;
      route: () => string;
    };
  }
}

const query = new URLSearchParams(location.search);

function picture(color: string): string {
  const square = `<rect width="8" height="8" fill="${color}"/>`;
  const drawing = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 8 8">${square}</svg>`;

  return `data:image/svg+xml,${encodeURIComponent(drawing)}`;
}

const sharedBot = {
  twitchUserId: '900',
  login: 'house_bot',
  pictureUrl: picture('orange'),
} as const satisfies BotSetup['sharedBot'];
const ownBot = {
  twitchUserId: '901',
  login: 'crumb_helper',
  pictureUrl: picture('teal'),
} as const satisfies BotSetup['speakingBot'];

let setup: BotSetup = {
  choice: null,
  ownBotAllowed: query.get('plan') !== 'without',
  sharedBot,
  speakingBot: null,
  isModerator: null,
  ownAccount: {
    twitchUserId: '100',
    login: 'crumb_tv',
    pictureUrl: picture('crimson'),
  },
  ownAccountCanChat: query.get('chat') !== 'refused',
};

const channel = `/api/v1/channels/${sampleChannelId}`;
const login = `/api/v1/auth/twitch/channels/${sampleChannelId}/bot/device`;
const done = (): Response => new Response(null, { status: 204 });

function reply(data: object | null): Response {
  return new Response(JSON.stringify({ status: 'success', data }), {
    status: 200,
    headers: { 'Content-Type': 'application/json' },
  });
}

function pollAnswer(): Response {
  const { poll } = window.botGuide;

  if (poll === 'authorized') {
    setup = {
      ...setup,
      choice: 'own',
      speakingBot: ownBot,
      isModerator: false,
    };
  }

  return poll === poll.toUpperCase()
    ? reply({ status: 'error', errorCode: poll })
    : reply({ status: poll });
}

function choose(body: string): Response {
  if (body.includes('shared')) {
    setup = {
      ...setup,
      choice: 'shared',
      speakingBot: sharedBot,
      isModerator: true,
    };
  } else {
    setup = {
      ...setup,
      choice: 'streamer',
      speakingBot: null,
      isModerator: null,
    };
  }

  return done();
}

function giveModerator(): Response {
  setup = { ...setup, isModerator: true };

  return done();
}

const reads: Record<string, () => Response> = {
  '/api/v1/channels': () => reply([
    {
      id: sampleChannelId,
      login: 'crumb_tv',
      displayName: 'crumb_tv',
      profileImageUrl: null,
      isLive: query.get('live') === 'yes',
      role: query.get('role') ?? 'broadcaster',
      provider: 'twitch',
      chatColor: null,
      suspension: null,
    },
  ]),
  [`${channel}/bot/setup`]: () => reply(setup),
};

const writes: Record<string, (body: string) => Response> = {
  [`${channel}/bot/choice`]: choose,
  [`${channel}/bot/hello`]: done,
  [`${channel}/moderation/moderators`]: giveModerator,
  [`${login}/poll`]: pollAnswer,
  [login]: () => reply({
    deviceCode: 'd1',
    userCode: 'ABCDEFGH',
    verificationUri: 'https://www.twitch.tv/activate',
    interval: 1,
    expiresIn: 1800,
  }),
};

client.use({
  async onRequest({ request }: { request: Request }) {
    const { pathname } = new URL(request.url);

    if (request.method === 'GET')
      return reads[pathname]?.();

    const body = await request.clone().text();

    window.botGuide.sent.push(`${request.method} ${pathname} ${body}`.trim());

    return writes[pathname]?.(body);
  },
});

applyAccent(defaultAccent);
startFakeApi();
await startLocale();

const preview = createPreviewApp('/app', false);

window.botGuide = {
  sent: [],
  poll: 'pending',
  route: () => String(preview.router.currentRoute.value.name ?? ''),
};

preview.app.mount('#app');
await preview.router.isReady();
// The dashboard layout calls this; the preview app draws the pages without that layout.
preview.app.runWithContext(() => effectScope().run(useBotGuideOpener));

document.body.dataset.ready = 'true';
