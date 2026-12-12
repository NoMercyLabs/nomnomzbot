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

import type { MaybeRefOrGetter } from 'vue';

import type { KeyParts } from '@/lib/array';

import { channelQuery, failed } from './channelQuery';
import { client } from './client';
import type { components } from './schema';

export type ProtectionStatus = components['schemas']['ProtectionStatus'];
export type ProtectionCheck = components['schemas']['ProtectionCheck'];

export const protectionStatusKey = (id: string | null): KeyParts => ['channels', id, 'protection-status'];

async function readProtectionStatus(channelId: string): Promise<ProtectionStatus> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/moderation/protection-status',
    { params: { path: { version: '1', channelId } } },
  );

  if (error !== undefined || !data?.data)
    throw failed('protection status', response.status, error);

  return data.data;
}

// One check per thing protection relies on, read live so a bot that lost its moderator badge shows at once.
export function useProtectionStatus(channelId: MaybeRefOrGetter<string | null>) {
  return channelQuery(channelId, protectionStatusKey, readProtectionStatus);
}
