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

import type { QueryClient } from '@tanstack/vue-query';

import { adminHandlers } from './admin';
import { attachHandlers, buildHub, type HubLink } from './hubConnection';
import { adminHubStatus } from './hubStatus';

// server/src/NomNomzBot.Api/Program.cs: app.MapHub<AdminHub>("/hubs/admin"), policy iam:manage
const hubPath = '/hubs/admin';

let link: HubLink | null = null;

// A caller without the operator right is refused at the handshake; the hub then stays offline.
export async function startAdminHub(queries: QueryClient): Promise<void> {
  if (link) return;

  const opening = buildHub(hubPath, adminHubStatus);

  attachHandlers(opening.connection, adminHandlers, () => ({ queries, channelId: null }));

  link = opening;

  if (await opening.open('once')) return;

  await opening.close();

  if (link === opening) {
    link = null;
  }
}

export async function stopAdminHub(): Promise<void> {
  const closing = link;

  link = null;
  await closing?.close();
}
