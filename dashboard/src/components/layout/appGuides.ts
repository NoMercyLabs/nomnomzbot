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

import type { SetupStep } from '@/api/setup';
import { splitLinks } from '@/lib/text';

// How a person makes the app of a service, step by step. The words are in common.appGuide.<provider>.<key>.
export type AppGuideStep = {
  key: string;
  // The page of the service this step happens on.
  open?: string;
  // Addresses of this bot to paste there, as paths after the bot's own address.
  paste?: string[];
  // Only for the admin form, which also asks for an API key or a bot token.
  admin?: boolean;
};

const connectPath = (provider: string): string => `/api/v1/integrations/${provider}/callback`;
const signInPath = (provider: string): string => `/api/v1/auth/${provider}/callback`;

const appGuides: Record<string, AppGuideStep[]> = {
  spotify: [
    { key: 'open', open: 'https://developer.spotify.com/dashboard' },
    { key: 'create' },
    { key: 'redirect', paste: [connectPath('spotify')] },
    { key: 'save' },
    { key: 'copy' },
  ],
  twitch: [
    { key: 'twoFactor', open: 'https://www.twitch.tv/settings/security' },
    { key: 'open', open: 'https://dev.twitch.tv/console/apps' },
    { key: 'redirect', paste: [signInPath('twitch')] },
    { key: 'create' },
    { key: 'copy' },
    { key: 'secret' },
  ],
  discord: [
    { key: 'open', open: 'https://discord.com/developers/applications' },
    { key: 'redirect', paste: [connectPath('discord')] },
    { key: 'copy' },
    { key: 'botToken', admin: true },
  ],
  youtube: [
    { key: 'enable', open: 'https://console.cloud.google.com/apis/library/browse?q=youtube' },
    { key: 'create', open: 'https://console.cloud.google.com/auth/clients' },
    { key: 'redirect', paste: [signInPath('youtube'), connectPath('youtube')] },
    { key: 'copy' },
    { key: 'publish', open: 'https://console.cloud.google.com/auth/audience' },
    {
      key: 'apiKey',
      open: 'https://console.cloud.google.com/apis/credentials',
      admin: true,
    },
  ],
  kick: [
    { key: 'account' },
    { key: 'open', open: 'https://kick.com/settings/developer' },
    { key: 'redirect', paste: [signInPath('kick')] },
    { key: 'webhook', paste: ['/api/v1/webhooks/kick'] },
    { key: 'scopes' },
    { key: 'copy' },
  ],
  twitter: [
    { key: 'open', open: 'https://console.x.com' },
    { key: 'type' },
    { key: 'redirect', paste: [signInPath('twitter')] },
    { key: 'copy' },
  ],
  patreon: [
    { key: 'open', open: 'https://www.patreon.com/portal/registration/register-clients' },
    { key: 'redirect', paste: [connectPath('patreon')] },
    { key: 'copy' },
  ],
  shopify: [
    { key: 'open', open: 'https://dev.shopify.com/dashboard/' },
    { key: 'redirect', paste: [connectPath('shopify')] },
    { key: 'scopes' },
    { key: 'copy' },
  ],
  treatstream: [
    { key: 'open', open: 'https://treatstream.com' },
    { key: 'redirect', paste: [connectPath('treatstream')] },
    { key: 'copy' },
  ],
};

export function appGuideOf(provider: string, admin: boolean): AppGuideStep[] {
  return (appGuides[provider] ?? []).filter((step) => admin || step.admin !== true);
}

// The bot's own public address, read from the redirect address it names itself. The page's address can differ
// from it, and the service refuses a redirect that is not exactly the same.
export function botOriginOf(steps: Pick<SetupStep, 'instructions'>[]): string | undefined {
  const address = steps
    .flatMap((step) => step.instructions)
    .flatMap(splitLinks)
    .find((part) => part.kind === 'paste');

  return address && new URL(address.value).origin;
}

// Spotify refuses a redirect address on localhost, and takes the loopback address in its place.
export function redirectOriginOf(provider: string, origin: string | undefined): string | undefined {
  if (provider !== 'spotify' || !origin)
    return origin;

  const address = new URL(origin);

  if (address.hostname === 'localhost') {
    address.hostname = '127.0.0.1';
  }

  return address.origin;
}
