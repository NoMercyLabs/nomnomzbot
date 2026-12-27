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
import { getAccessToken, isSessionRefused, renewAccessToken } from '@/api/auth';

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

// What a failed try means: try again at once, try again after a wait, or stop for good.
type Failure = 'again' | 'later' | 'refused';

// The handshake answers 401 for a token that ran out, and SignalR names that code only in the message.
// A 403, or a 401 for a token that is brand new, is a refusal that no other token changes.
async function afterFailure(reason: string, sentToken: string, renewed: boolean): Promise<Failure> {
  const code = /Status code '(401|403)'/u.exec(reason)?.[1];

  if (code === undefined)
    return 'later';

  if (code === '403' || renewed)
    return 'refused';

  if (await renewAccessToken(sentToken))
    return 'again';

  return isSessionRefused()
    ? 'refused'
    : 'later';
}

export type HubLink = {
  connection: HubConnection;
  // False when the link was closed first, when the bot refused the person, or when the only try failed.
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

  async function attempt(renewed: boolean): Promise<'connected' | Failure> {
    const sentToken = getAccessToken();

    try {
      await connection.start();

      return 'connected';
    } catch (error) {
      return afterFailure(String(error), sentToken, renewed);
    }
  }

  async function open(tries: 'until connected' | 'once'): Promise<boolean> {
    let failedTries = 0;
    let renewed = false;

    while (!closing.signal.aborted) {
      const result = await attempt(renewed);

      renewed = result === 'again';

      if (closing.signal.aborted)
        return false;

      if (result === 'connected' || result === 'refused') {
        status.value = result;

        return result === 'connected';
      }

      if (result === 'later') {
        if (tries === 'once')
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
