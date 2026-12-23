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

import { QueryClient } from '@tanstack/vue-query';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { FakeHubConnection, fakeSignalR } from './fakeSignalR';

vi.mock('@microsoft/signalr', (importOriginal) =>
  fakeSignalR(importOriginal));

beforeEach(() => {
  vi.resetModules();
  FakeHubConnection.instances = [];
});

const clientsFolder = join(__dirname, '../../../../server/src/NomNomzBot.Api/Hubs/Clients');
const interfaceMethod = /^\s*Task\s+(\w+)\s*\(/gm;

// The hub methods the server can call on a client are the methods of its typed client interface.
function serverMethods(file: string): string[] {
  const text = readFileSync(join(clientsFolder, file), 'utf8');

  return [...text.matchAll(interfaceMethod)].map((match) => match[1] ?? '');
}

describe('dashboard listeners match what the server sends', () => {
  it('reads the server interfaces', () => {
    expect(serverMethods('IDashboardClient.cs')).toContain('ChannelEvent');
    expect(serverMethods('IAdminClient.cs')).toContain('ReceiveSystemStatus');
  });

  // A page that comes back to the front calls this to tell a live link from a dead one.
  it.each(['DashboardHub.cs', 'AdminHub.cs'])('%s answers a ping', (file) => {
    const hub = readFileSync(join(clientsFolder, '..', file), 'utf8');

    expect(hub).toContain('public Task Ping()');
  });

  // The dashboard hub carries one generic ChannelEvent with a type; a listener named after a type never fires.
  it('every dashboard hub listener is a method of IDashboardClient', async () => {
    const { startDashboardHub } = await import('../dashboardHub');

    await startDashboardHub(new QueryClient());

    const listened = [...FakeHubConnection.at(0).handlers.keys()];
    const unknown = listened.filter((name) => !serverMethods('IDashboardClient.cs').includes(name));

    expect(listened.length).toBeGreaterThan(0);
    expect(unknown).toEqual([]);
  });

  it('every admin hub listener is a method of IAdminClient', async () => {
    const { startAdminHub } = await import('../adminHub');

    await startAdminHub(new QueryClient());

    const listened = [...FakeHubConnection.at(0).handlers.keys()];
    const unknown = listened.filter((name) => !serverMethods('IAdminClient.cs').includes(name));

    expect(listened.length).toBeGreaterThan(0);
    expect(unknown).toEqual([]);
  });
});
