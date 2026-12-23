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

import { HubConnection, HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { promiseTimeout } from '@vueuse/core';
import type { Ref } from 'vue';

import { activeBot } from '@/api/activeBot';
import { getAccessToken } from '@/api/auth';

import type { HubEventContext, HubEventHandler } from './hubEvent';
import type { HubStatus } from './hubStatus';

// A lost link is tried again at once; these are the waits after each failed try, the last one repeating.
const longestWait = 10_000;
const retryWaits = [1_000, 2_000, 5_000, longestWait] as const;

// How long a link may take to answer after the page comes back before it counts as dead.
const answerDeadline = 3_000;

// Between half and all of the wait, so a bot restart does not bring every open page back in the same moment.
function retryWait(failedTries: number): number {
  return (retryWaits[failedTries] ?? longestWait) * (0.5 + Math.random() / 2);
}

export type HubLink = {
  connection: HubConnection;
  // False when the link was closed first, or when the only try failed.
  open: (tries: 'until connected' | 'once') => Promise<boolean>;
  close: () => Promise<void>;
};

// The same base address as the API client. The server reads the token from the query string on /hubs paths;
// the client logs that URL at Information level, so logging stays at Warning to keep the token out of the console.
function buildConnection(path: string): HubConnection {
  return new HubConnectionBuilder()
    .withUrl(new URL(path, activeBot.value).toString(), {
      accessTokenFactory: getAccessToken,
      timeout: 10_000,
    })
    .configureLogging(LogLevel.Warning)
    .build();
}

// One link that stays up until it is closed. SignalR's own reconnect cannot be woken during a wait, and a phone
// cuts the link whenever the page leaves the screen, so the retry loop lives here and coming back ends the wait.
export function buildHub(
  path: string,
  status: Ref<HubStatus>,
  onReconnected: () => void = () => {},
) {
  const connection = buildConnection(path);
  const closing = new AbortController();
  let endWait = () => {};
  let checking = false;

  // True when something ended the wait early.
  async function waitOrWake(time: number): Promise<boolean> {
    const woken = new Promise<boolean>((resolve) => {
      endWait = () => resolve(true);
    });

    return Promise.race([woken, promiseTimeout(time).then(() => false)]);
  }

  async function open(tries: 'until connected' | 'once'): Promise<boolean> {
    let failedTries = 0;

    while (!closing.signal.aborted) {
      try {
        await connection.start();

        if (closing.signal.aborted)
          return false;

        status.value = 'connected';

        return true;
      } catch {
        if (closing.signal.aborted || tries === 'once')
          return false;

        status.value = 'reconnecting';
        const woken = await waitOrWake(retryWait(failedTries));

        failedTries = woken
          ? 0
          : failedTries + 1;
      }
    }

    return false;
  }

  async function reopen(): Promise<void> {
    if (await open('until connected')) {
      onReconnected();
    }
  }

  // A phone can drop the socket without telling the page. Any answer counts, also a refusal; a link that
  // closes during the check rejects the call and is opened again by onclose.
  async function replaceDeadLink(): Promise<void> {
    if (checking || status.value !== 'connected') return;

    checking = true;
    const answer = connection.invoke('Ping').then(() => true, () => true);
    const answered = await Promise.race([
      answer,
      promiseTimeout(answerDeadline).then(() => false),
    ]);

    checking = false;

    if (!answered && !closing.signal.aborted) {
      await connection.stop();
    }
  }

  function wake(): void {
    if (document.visibilityState === 'hidden') return;

    endWait();
    void replaceDeadLink();
  }

  connection.onclose(() => {
    if (closing.signal.aborted) return;

    status.value = 'reconnecting';
    void reopen();
  });

  document.addEventListener('visibilitychange', wake, { signal: closing.signal });
  window.addEventListener('pageshow', wake, { signal: closing.signal });
  window.addEventListener('online', wake, { signal: closing.signal });

  async function close(): Promise<void> {
    closing.abort();
    endWait();
    await connection.stop();
    status.value = 'offline';
  }

  return {
    connection,
    open,
    close,
  } as const satisfies HubLink;
}

export function attachHandlers(
  connection: HubConnection,
  handlers: readonly HubEventHandler<never>[],
  context: () => HubEventContext,
): void {
  for (const { event, handle } of handlers) {
    connection.on(event, (payload: never) => {
      handle(context(), payload);
    });
  }
}
