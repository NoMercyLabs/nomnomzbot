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

import type { RouteLocationRaw } from 'vue-router';

import { ensureQuery } from '@/api/queryClient';
import { systemStatusQuery } from '@/api/system';

import { closedReason } from './closedAddress';

// A page that exists only for hosted billing opens on a hosted (saas) instance; on a self-hosted one the visit goes
// to the home page, like any page the person may not open. Self-host has no plans: every feature is on.
export async function saasOnly(): Promise<true | RouteLocationRaw> {
  const instance = await ensureQuery(systemStatusQuery);

  if (instance.isSaas)
    return true;

  closedReason.value = 'hosted';

  return { name: 'dashboard-home' };
}
