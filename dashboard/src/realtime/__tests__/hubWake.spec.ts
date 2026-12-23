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

type Hub = typeof import('../dashboardHub');

let hub: Hub;

function show(state: DocumentVisibilityState): void {
  vi.spyOn(document, 'visibilityState', 'get').mockReturnValue(state);
  document.dispatchEvent(new Event('visibilitychange'));
}

// A hub that lost its link and failed often enough to sit in the longest wait.
async function waitingLong(): Promise<FakeHubConnection> {
  const connection = FakeHubConnection.at(0);

  FakeHubConnection.startFailures = 1000;
  connection.lifecycle.close();
  await vi.advanceTimersByTimeAsync(120_000);
  FakeHubConnection.startFailures = 0;

  return connection;
}

beforeEach(async () => {
  vi.resetModules();
  vi.useFakeTimers();
  // The longest wait every time, so a try that comes early can only come from the wake-up.
  vi.spyOn(Math, 'random').mockReturnValue(0.999);
  FakeHubConnection.instances = [];
  FakeHubConnection.startFailures = 0;
  FakeHubConnection.startCalls = 0;
  hub = await import('../dashboardHub');
  await hub.watchChannel('c1');
  await hub.startDashboardHub(new QueryClient());
});

afterEach(async () => {
  await hub.stopDashboardHub();
  vi.restoreAllMocks();
  vi.useRealTimers();
});

describe('coming back to the page', () => {
  it.each([
    ['the page is shown again', () => show('visible')],
    ['the page is restored', () => window.dispatchEvent(new Event('pageshow'))],
    ['the network returns', () => window.dispatchEvent(new Event('online'))],
  ])('connects at once and joins the channel when %s', async (_, comeBack) => {
    const connection = await waitingLong();
    const { dashboardHubStatus } = await import('../hubStatus');

    expect(dashboardHubStatus.value).toBe('reconnecting');
    connection.invocations.length = 0;
    comeBack();
    await vi.advanceTimersByTimeAsync(0);

    expect(dashboardHubStatus.value).toBe('connected');
    expect(connection.invocations).toContainEqual(['JoinChannel', 'c1']);
  });

  it('starts again with the short waits when the first try after coming back fails', async () => {
    await waitingLong();
    const { dashboardHubStatus } = await import('../hubStatus');

    FakeHubConnection.startFailures = 1;
    show('visible');
    await vi.advanceTimersByTimeAsync(1_000);

    expect(dashboardHubStatus.value).toBe('connected');
  });

  it('hiding the page does not cut a wait short', async () => {
    await waitingLong();
    const calls = FakeHubConnection.startCalls;

    show('hidden');
    await vi.advanceTimersByTimeAsync(0);

    expect(FakeHubConnection.startCalls).toBe(calls);
  });

  it('replaces a link that died while the page was away and still looks connected', async () => {
    const connection = FakeHubConnection.at(0);
    const calls = FakeHubConnection.startCalls;

    connection.silent = true;
    show('visible');
    await vi.advanceTimersByTimeAsync(3_000);

    expect(connection.stopped).toBe(true);
    expect(FakeHubConnection.startCalls).toBe(calls + 1);
  });

  it('keeps a link that answers', async () => {
    const connection = FakeHubConnection.at(0);

    show('visible');
    await vi.advanceTimersByTimeAsync(10_000);

    expect(connection.stopped).toBe(false);
    expect(connection.invocations).toContainEqual(['Ping']);
  });

  it('does nothing after the hub was stopped', async () => {
    await hub.stopDashboardHub();
    const calls = FakeHubConnection.startCalls;

    show('visible');
    await vi.advanceTimersByTimeAsync(60_000);

    expect(FakeHubConnection.startCalls).toBe(calls);
  });
});
