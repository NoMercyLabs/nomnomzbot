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

import { queryOptions, skipToken } from '@tanstack/vue-query';

import type { components } from './schema';
import { activeBot } from './activeBot';
import { acceptAccessToken } from './auth';
import { client } from './client';
import { failed } from './errors';

export type LoginProvider = components['schemas']['LoginProvider'];
export type DeviceCode = components['schemas']['DeviceCodeStart'];
export type DeviceOutcome = 'authorized' | 'expired' | 'denied' | 'error';

export type DeviceApproval = {
  status: DeviceOutcome | 'pending' | 'slow_down';
  intervalMs: number;
};

const approvalStatuses: ReadonlySet<string> = new Set([
  'pending',
  'slow_down',
  'authorized',
  'expired',
  'denied',
]);

// The bot may answer with a status this client does not know yet; that ends the wait as an error.
function toApprovalStatus(status: string): DeviceApproval['status'] {
  return approvalStatuses.has(status)
    ? (status as DeviceApproval['status'])
    : 'error';
}

const version = { version: '1' };
const slowDownMs: number = 5000;

const defaultRetrySeconds: number = 60;

// The bot refused the call for now (429). The login page counts the wait down instead of
// claiming that no sign-in is set up.
export class RateLimitedError extends Error {
  readonly retryAfterSeconds: number;

  constructor(retryAfterSeconds: number) {
    super('rate limited');
    this.retryAfterSeconds = retryAfterSeconds;
  }
}

function retryAfterSeconds(response: Response): number {
  const seconds = Number(response.headers.get('Retry-After'));

  return Number.isFinite(seconds) && seconds > 0
    ? Math.ceil(seconds)
    : defaultRetrySeconds;
}

async function fetchProviders(): Promise<LoginProvider[]> {
  const { data, error, response } = await client.GET('/api/v{version}/auth/providers', {
    params: { path: version },
  });

  if (response.status === 429)
    throw new RateLimitedError(retryAfterSeconds(response));

  if (error !== undefined)
    throw failed('sign-in providers', response.status, error);

  return data?.data ?? [];
}

export const providersQuery = queryOptions({
  queryKey: ['auth', 'providers'],
  queryFn: fetchProviders,
  // A refused call is not tried again by itself: that only spends the limit the page is waiting out.
  retry: (failures: number, error: Error) => !(error instanceof RateLimitedError) && failures < 3,
});

// person: who you are, with the smallest set of permissions. viewer: read chat, type in it, use your own emotes.
export type LoginRole = 'person' | 'viewer' | 'moderator' | 'broadcaster';

export type SignInExtras = {
  // The bot redeems it on the channel that a streamer sign-in sets up.
  invite?: string;
  // The new sign-in joins the person who is signed in now.
  link?: boolean;
};

// Twitch has its own route; every other provider goes through the shared PKCE authorize route.
// A role asks the platform for only the scopes that role uses.
export function signInUrl(
  provider: string,
  returnTo: string,
  role: LoginRole,
  { invite, link = false }: SignInExtras = {},
): string {
  // return_origin: some browsers (Brave) send no Referer, so the bot cannot tell which page to come back to.
  const query = new URLSearchParams({
    client: 'web',
    return_to: returnTo,
    return_origin: window.location.origin,
    role,
  });

  if (invite) {
    query.set('invite', invite);
  }

  if (link) {
    query.set('link', 'true');
  }

  const path =
    provider === 'twitch'
      ? 'auth/twitch'
      : `auth/${encodeURIComponent(provider)}/authorize`;

  return `${activeBot.value}/api/v1/${path}?${query}`;
}

export async function startDeviceSignIn(
  provider: string,
  role: LoginRole,
): Promise<DeviceCode | null> {
  const { data } = await client.POST('/api/v{version}/auth/{provider}/device', {
    params: { path: { ...version, provider }, query: { role } },
  });

  return data?.data ?? null;
}

async function pollOnce(provider: string, deviceCode: string): Promise<string> {
  const { data } = await client.POST('/api/v{version}/auth/{provider}/device/poll', {
    params: { path: { ...version, provider }, query: { client: 'web' } },
    body: { deviceCode },
    credentials: 'include',
  });
  const poll = data?.data;

  if (poll?.status === 'authorized' && poll.auth) {
    acceptAccessToken(poll.auth.accessToken);
  }

  return poll?.status ?? 'error';
}

function isWaiting(approval: DeviceApproval | undefined): boolean {
  return approval?.status === 'pending' || approval?.status === 'slow_down';
}

// How one poll is asked: signing in and linking a second account wait the same way on another call.
export type DevicePoller = {
  scope: string;
  poll: (provider: string, deviceCode: string) => Promise<string>;
};

const signInPoller = { scope: 'device', poll: pollOnce } as const satisfies DevicePoller;

// Polls until the visitor approves the code on the provider's site, or it ends another way.
// The query stops by itself when the code panel unmounts, and waits while there is no code yet.
export function deviceApprovalQuery(
  provider: string,
  code: DeviceCode | null,
  poller: DevicePoller = signInPoller,
) {
  const queryKey = ['auth', poller.scope, provider, code?.deviceCode ?? null] as const;

  return queryOptions({
    queryKey,
    queryFn: code
      ? async ({ client: queries }): Promise<DeviceApproval> => {
        const previous = queries.getQueryData<DeviceApproval>(queryKey);
        const status = await poller.poll(provider, code.deviceCode);
        const intervalMs: number =
          (previous?.intervalMs ?? 0) + (status === 'slow_down'
            ? slowDownMs
            : 0);

        return { status: toApprovalStatus(status), intervalMs };
      }
      : skipToken,
    initialData: () => ({
      status: 'pending',
      intervalMs: Number(code?.interval ?? 0) * 1000,
    }) as const satisfies DeviceApproval,
    staleTime: Infinity,
    retry: false,
    refetchOnWindowFocus: false,
    refetchIntervalInBackground: true,
    refetchInterval: (query) =>
      query.state.status !== 'error' && isWaiting(query.state.data)
        ? query.state.data!.intervalMs
        : false,
  });
}
