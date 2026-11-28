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
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { toast } from 'vue-sonner';

import { FakeHubConnection, fakeSignalR } from './fakeSignalR';

const warning = vi.hoisted(() => vi.fn<typeof toast.warning>());

vi.mock('vue-sonner', () => ({ toast: { warning } }));

vi.mock('@microsoft/signalr', (importOriginal) =>
  fakeSignalR(importOriginal));

async function started(): Promise<FakeHubConnection> {
  const hub = await import('../dashboardHub');

  await hub.startDashboardHub(new QueryClient());
  await hub.watchChannel('c1');

  return FakeHubConnection.at(FakeHubConnection.instances.length - 1);
}

function send(connection: FakeHubConnection, type: string, data: unknown): void {
  connection.receive('ChannelEvent', {
    type,
    broadcasterId: 'c1',
    userId: null,
    userDisplayName: null,
    data,
    timestamp: '2026-10-15T20:00:00Z',
  });
}

beforeEach(() => {
  vi.resetModules();
  warning.mockClear();
  FakeHubConnection.instances = [];
});

describe('live-game.start-blocked reaches the streamer', () => {
  it('writes a known reason in the dashboard language, not the server sentence', async () => {
    const connection = await started();
    const { i18n } = await import('@/i18n');
    const nl = await import('@/i18n/locales/nl.json');

    i18n.global.mergeLocaleMessage('nl', nl.default);
    i18n.global.locale.value = 'nl';

    send(connection, 'live-game.start-blocked', {
      game: 'Drop',
      code: 'OVERLAY_NOT_ON_STREAM',
      message: 'SERVER ENGLISH',
    });

    const sentence = nl.default.liveGame.startBlocked.OVERLAY_NOT_ON_STREAM;

    expect(warning).toHaveBeenCalledTimes(1);
    expect(warning).toHaveBeenCalledWith(sentence.replace('{game}', 'Drop'));
  });

  it('shows the server message for a reason the dashboard does not know', async () => {
    const connection = await started();

    send(connection, 'live-game.start-blocked', {
      game: 'Drop',
      code: 'SOMETHING_NEW',
      message: 'Drop did not start: a new reason.',
    });

    expect(warning).toHaveBeenCalledWith('Drop did not start: a new reason.');
  });

  it('ignores a push without a message and other event types', async () => {
    const connection = await started();

    send(connection, 'live-game.start-blocked', { game: 'Drop' });
    send(connection, 'something-else', { message: 'nope' });

    expect(warning).not.toHaveBeenCalled();
  });
});
