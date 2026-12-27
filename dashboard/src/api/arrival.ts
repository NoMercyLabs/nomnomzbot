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

import { queryOptions } from '@tanstack/vue-query';
import type { Client } from 'openapi-fetch';

import { moderatedChannelsQuery, myChannelsQuery } from './channels';
import { client } from './client';
import { ApiError, problemError, type ApiOperation } from './errors';
import { queryClient } from './queryClient';
import type { DeviceCode } from './signIn';

export type ArrivalIntent = 'stream' | 'moderate' | 'watch';

export type ArrivalChannel = {
  id: string;
  name: string;
  login: string;
  platform: string;
  role: string;
};

// Who just signed in, and where they belong. The bot leaves empty fields out.
export type Arrival = {
  known: boolean;
  intent?: ArrivalIntent | null;
  platform: string;
  login: string;
  displayName: string;
  ownChannelId?: string | null;
  channels?: ArrivalChannel[];
};

type ApiVersion = { version: string };
type Answer<T> = {
  200: {
    headers: { [name: string]: string };
    content: { 'application/json': { data?: T | null } };
  };
};
type Call<T, Body = undefined> = {
  parameters: { path: ApiVersion };
  requestBody?: Body extends undefined
    ? undefined
    : { content: { 'application/json': Body } };
  responses: Answer<T>;
};

// The types of server/openapi/v1.json replace these once the arrival endpoints are in it.
type ArrivalPaths = {
  '/api/v{version}/auth/arrival': {
    get: Call<Arrival>;
    put: Call<Arrival, { intent: ArrivalIntent }>;
  };
  '/api/v{version}/auth/arrival/channel': { post: Call<Arrival> };
  '/api/v{version}/auth/{provider}/device': {
    post: {
      parameters: { path: ApiVersion & { provider: string }; query?: { role?: string } };
      responses: Answer<DeviceCode>;
    };
  };
};

export const arrivalClient = client as Client<ArrivalPaths>;

const params = { path: { version: '1' } } as const;

type Reply = {
  data?: { data?: Arrival | null };
  error?: object;
  response: Response;
};

function arrivalOf(operation: ApiOperation, { data, error, response }: Reply): Arrival {
  const arrival = data?.data;

  if (!arrival)
    throw problemError(operation, response.status, error);

  return arrival;
}

async function fetchArrival(): Promise<Arrival> {
  return arrivalOf(
    'arrival',
    await arrivalClient.GET('/api/v{version}/auth/arrival', { params }),
  );
}

export const arrivalQuery = queryOptions({
  queryKey: ['auth', 'arrival'],
  queryFn: fetchArrival,
  // An answer decides where a person goes, so an old one never does.
  staleTime: 0,
  gcTime: 0,
  // The page has its own Try again.
  retry: false,
});

export async function saveArrivalIntent(intent: ArrivalIntent): Promise<Arrival> {
  return arrivalOf(
    'arrival intent',
    await arrivalClient.PUT('/api/v{version}/auth/arrival', { params, body: { intent } }),
  );
}

// Makes the channel of the platform the person signed in with.
export async function createOwnChannel(): Promise<Arrival> {
  return arrivalOf(
    'arrival channel',
    await arrivalClient.POST('/api/v{version}/auth/arrival/channel', { params }),
  );
}

export function needsStreamerPermissions(error: Error | null): boolean {
  return error instanceof ApiError && error.serverCode === 'STREAMER_PERMISSIONS_NEEDED';
}

// The other ways the bot refuses to make a channel; asking again changes nothing for these.
const channelRefusals = {
  TWO_ACCOUNTS: 'twoAccounts',
  CHANNEL_DELETED: 'channelDeleted',
} as const;

function isChannelRefusal(code: string): code is keyof typeof channelRefusals {
  return Object.hasOwn(channelRefusals, code);
}

export function channelRefusalOf(error: Error) {
  const code = error instanceof ApiError
    ? error.serverCode ?? ''
    : '';

  return isChannelRefusal(code)
    ? channelRefusals[code]
    : undefined;
}

// The router reads the channel lists from the cache without asking again, so a new channel drops them.
export function forgetChannelLists(): void {
  queryClient.removeQueries({ queryKey: myChannelsQuery.queryKey });
  queryClient.removeQueries({ queryKey: moderatedChannelsQuery.queryKey });
}
