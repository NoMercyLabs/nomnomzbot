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
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { FakeHubConnection, fakeSignalR } from './fakeSignalR';

vi.mock('@microsoft/signalr', (importOriginal) =>
  fakeSignalR(importOriginal));

// What the refresh call answers, and how often it was asked.
let refreshStatus = 200;
let refreshes = 0;

beforeEach(() => {
  vi.resetModules();
  vi.useFakeTimers();
  FakeHubConnection.instances = [];
  FakeHubConnection.startFailures = 0;
  FakeHubConnection.startCalls = 0;
  FakeHubConnection.refusal = null;
  refreshStatus = 200;
  refreshes = 0;

  vi.stubGlobal(
    'fetch',
    vi.fn(async () => {
      refreshes += 1;

      return refreshStatus === 200
        ? new Response(JSON.stringify({ data: { accessToken: 'fresh' } }), { status: 200 })
        : new Response('{}', { status: refreshStatus });
    }),
  );
});

afterEach(() => {
  FakeHubConnection.refusal = null;
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

// The bot takes the fresh token only; the one the page holds ran out.
function onlyFreshTokens(): void {
  FakeHubConnection.refusal = (token) =>
    token === 'fresh'
      ? null
      : 401;
}

async function connectedHubs() {
  const { acceptAccessToken } = await import('@/api/auth');
  const dashboard = await import('../dashboardHub');
  const admin = await import('../adminHub');
  const status = await import('../hubStatus');

  acceptAccessToken('expired');
  await dashboard.startDashboardHub(new QueryClient());
  await admin.startAdminHub(new QueryClient());

  return status;
}

// A release: both links drop, and the bot that comes back checks the token.
async function release(): Promise<void> {
  FakeHubConnection.at(0).lifecycle.close();
  FakeHubConnection.at(1).lifecycle.close();
  await vi.advanceTimersByTimeAsync(60_000);
}

describe('a hub whose token ran out', () => {
  it('asks for a new token on reconnect and connects, on both hubs', async () => {
    const { dashboardHubStatus, adminHubStatus } = await connectedHubs();

    onlyFreshTokens();
    await release();

    expect(dashboardHubStatus.value).toBe('connected');
    expect(adminHubStatus.value).toBe('connected');
    expect(refreshes).toBe(1);
  });

  it('asks for a new token on the first connect too', async () => {
    onlyFreshTokens();

    const { dashboardHubStatus, adminHubStatus } = await connectedHubs();

    expect(dashboardHubStatus.value).toBe('connected');
    expect(adminHubStatus.value).toBe('connected');
  });

  it('keeps trying while the refresh itself cannot be answered', async () => {
    const { dashboardHubStatus } = await connectedHubs();

    refreshStatus = 503;
    onlyFreshTokens();
    await release();

    expect(dashboardHubStatus.value).toBe('reconnecting');

    refreshStatus = 200;
    await vi.advanceTimersByTimeAsync(60_000);

    expect(dashboardHubStatus.value).toBe('connected');
  });
});

describe('a hub that refuses the person', () => {
  // Both statuses, and how often a link was still tried in the five minutes after the refusal.
  async function afterFiveMinutes() {
    const { dashboardHubStatus, adminHubStatus } = await import('../hubStatus');
    const calls = FakeHubConnection.startCalls;

    await vi.advanceTimersByTimeAsync(300_000);

    return {
      tries: FakeHubConnection.startCalls - calls,
      dashboard: dashboardHubStatus.value,
      admin: adminHubStatus.value,
    };
  }

  const stopped = {
    tries: 0,
    dashboard: 'refused',
    admin: 'refused',
  };

  it('stops when the bot gives no new token', async () => {
    await connectedHubs();
    refreshStatus = 401;
    onlyFreshTokens();
    await release();

    expect(await afterFiveMinutes()).toEqual(stopped);
  });

  it('stops when the bot refuses the new token as well', async () => {
    await connectedHubs();
    FakeHubConnection.refusal = () => 401;
    await release();

    expect(await afterFiveMinutes()).toEqual(stopped);
  });

  it('stops at once on a 403, with no refresh', async () => {
    await connectedHubs();
    FakeHubConnection.refusal = () => 403;
    await release();

    expect(await afterFiveMinutes()).toEqual(stopped);
    expect(refreshes).toBe(0);
  });

  it('a sign-out clears the refusal', async () => {
    const { adminHubStatus } = await connectedHubs();
    const admin = await import('../adminHub');

    FakeHubConnection.refusal = () => 403;
    await release();
    await admin.stopAdminHub();

    expect(adminHubStatus.value).toBe('offline');
  });
});
