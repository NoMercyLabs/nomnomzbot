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
      // Opens a page by its route name, for a page the guide does not link to.
      open: (name: string) => Promise<void>;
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

// `?twitch=done` starts with the Twitch chat already answered, so only Kick is open.
const twitchDone = query.get('twitch') === 'done';

let setup: BotSetup = {
  choice: twitchDone
    ? 'shared'
    : null,
  ownBotAllowed: query.get('plan') !== 'without',
  sharedBot,
  speakingBot: twitchDone
    ? sharedBot
    : null,
  isModerator: twitchDone
    ? true
    : null,
  ownAccount: {
    twitchUserId: '100',
    login: 'crumb_tv',
    pictureUrl: picture('crimson'),
  },
  ownAccountCanChat: query.get('chat') !== 'refused',
};

// `?kick=none|own|shared|streamer` adds a Kick channel with that answer; without it there is none.
const kickStart = query.get('kick');
const kickBot = {
  twitchUserId: '201',
  login: 'crumb_helper',
  pictureUrl: picture('teal'),
} as const satisfies BotSetup['speakingBot'];

function kickAnswer(choice: string | null): BotSetup {
  return {
    choice: choice === 'none'
      ? null
      : choice,
    ownBotAllowed: true,
    speakingBot: choice === 'own'
      ? kickBot
      : null,
    ownAccount: {
      twitchUserId: '200',
      login: 'crumb_tv',
      pictureUrl: picture('crimson'),
    },
    ownAccountCanChat: query.get('kickChat') !== 'refused',
  };
}

let kickSetup = kickAnswer(kickStart);

function chooseKick(body: string): Response {
  const choice = body.includes('shared')
    ? 'shared'
    : 'streamer';

  kickSetup = kickAnswer(choice);

  return done();
}

function channelRow(id: string, provider: string): object {
  return {
    id,
    login: 'crumb_tv',
    displayName: 'crumb_tv',
    profileImageUrl: null,
    isLive: query.get('live') === 'yes',
    role: query.get('role') ?? 'broadcaster',
    provider,
    chatColor: null,
    suspension: null,
  };
}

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
    channelRow(sampleChannelId, 'twitch'),
    ...(kickStart === null
      ? []
      : [channelRow('k1', 'kick')]),
  ]),
  [`${channel}/bot/setup`]: () => reply(setup),
  '/api/v1/channels/k1/bot/setup': () => reply(kickSetup),
};

const writes: Record<string, (body: string) => Response> = {
  [`${channel}/bot/choice`]: choose,
  '/api/v1/channels/k1/bot/choice': chooseKick,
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
  open: async (name: string) => {
    await preview.router.push({ name });
  },
};

preview.app.mount('#app');
await preview.router.isReady();
// The dashboard layout calls this; the preview app draws the pages without that layout.
preview.app.runWithContext(() => effectScope().run(useBotGuideOpener));

document.body.dataset.ready = 'true';
