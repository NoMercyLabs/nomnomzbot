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

import type { HubConnection } from '@microsoft/signalr';
import type { QueryClient } from '@tanstack/vue-query';

import { promiseTimeout } from '@vueuse/core';

import { merge } from '@/lib/array';

import { channelHandlers } from './channels';
import { chatHandlers } from './chat';
import { chatAttentionHandlers } from './chatAttention';
import { externalChatHandlers } from './externalChat';
import { communityHandlers } from './community';
import { attachHandlers, buildHub, retryDelay } from './hubConnection';
import { dashboardHubStatus, dashboardJoinErrors } from './hubStatus';
import { liveHandlers } from './liveSync';
import { mediaShareHandlers } from './mediaShare';
import { obsHandlers } from './obs';
import type { JoinChannelResult } from './payloads';
import { viewerHandlers } from './viewer';

// server/src/NomNomzBot.Api/Program.cs: app.MapHub<DashboardHub>("/hubs/dashboard")
const hubPath = '/hubs/dashboard';

let connection: HubConnection | null = null;
let joinedChannel: string | null = null;
// The channel a viewer page follows for its queue pushes.
let viewerMusicChannel: string | null = null;
let viewerChatChannel: string | null = null;
// The Twitch channels the bot does not serve that pages read on the viewer's own token (chat-client.md 9a).
const externalChats = new Set<string>();
// The channels watched with their own event classes (the chat page). Separate from joinedChannel, which the other pages use.
const watched = new Map();

export type ChannelWatch = { id: string; classes: string[] };

function recordJoinError(channelId: string, message: string): void {
  dashboardJoinErrors.value = [
    ...dashboardJoinErrors.value.filter((error) => error.channelId !== channelId),
    { channelId, message },
  ];
}

// A refused join answers success false instead of throwing, so the answer is the only sign of it.
function settleJoin(channelId: string, result: JoinChannelResult | undefined): void {
  dashboardJoinErrors.value = dashboardJoinErrors.value.filter(
    (error) => error.channelId !== channelId,
  );

  if (result && !result.success) {
    recordJoinError(channelId, result.error ?? 'The join was refused.');
  }
}

// True only while the transport is up. A call while it starts, reconnects or closes would throw, so it waits:
// the start and the reconnect both join the current channel and the watched set again.
let linked = false;

// eslint-disable-next-line no-restricted-syntax -- a hub invoke takes any serializable argument
async function send<T>(method: string, ...args: unknown[]): Promise<T | undefined> {
  if (!connection || !linked) return;

  try {
    return await connection.invoke<T>(method, ...args);
  } catch {
    // The link dropped during the call; the reconnect joins again.
    return undefined;
  }
}

async function join(channelId: string): Promise<void> {
  const result = await send<JoinChannelResult>('JoinChannel', channelId);

  settleJoin(channelId, result);
}

async function joinWithClasses(channelId: string, classes: string[]): Promise<void> {
  const result = await send<JoinChannelResult>('Subscribe', channelId, classes);

  settleJoin(channelId, result);
}

async function joinWatched(): Promise<void> {
  await Promise.all(
    [...watched].map(([channelId, classes]) => joinWithClasses(channelId, classes)),
  );
}

// Tries to start until it works. Stopping the hub (which clears `connection`) ends the loop; the answer is false then.
// The first wait is the second delay step because the first attempt just failed.
async function startWithRetry(hub: HubConnection): Promise<boolean> {
  for (let attempt = 1; connection === hub; attempt++) {
    try {
      await hub.start();

      return connection === hub;
    } catch {
      dashboardHubStatus.value = 'reconnecting';
      await promiseTimeout(retryDelay(attempt));
    }
  }

  return false;
}

// Groups belong to a connection id, so a new connection after a drop joins the channel again.
// Whatever changed while the link was down is unknown, so every active query loads again.
function afterReconnect(queries: QueryClient): void {
  void queries.invalidateQueries();

  if (joinedChannel) {
    void join(joinedChannel);
  }

  void joinWatched();
  void joinViewerMusic();
  void rejoinExternalChats();
}

async function rejoinExternalChats(): Promise<void> {
  for (const id of externalChats) {
    await send('JoinTwitchChat', id);
  }
}

async function joinViewerMusic(): Promise<void> {
  if (viewerMusicChannel) {
    await send('JoinViewerMusic', viewerMusicChannel);
  }

  if (viewerChatChannel) {
    await send('JoinViewerChat', viewerChatChannel);
  }
}

export async function startDashboardHub(queries: QueryClient): Promise<void> {
  if (connection) return;

  const hub = buildHub(hubPath, dashboardHubStatus);

  attachHandlers(
    hub,
    merge(
      channelHandlers,
      communityHandlers,
      chatHandlers,
      chatAttentionHandlers,
      externalChatHandlers,
      liveHandlers,
      mediaShareHandlers,
      obsHandlers,
      viewerHandlers,
    ),
    () => ({
      queries,
      channelId: joinedChannel,
    }),
  );

  hub.onreconnecting(() => {
    linked = false;
  });

  hub.onclose(() => {
    linked = false;
  });

  hub.onreconnected(() => {
    linked = true;
    afterReconnect(queries);
  });

  connection = hub;

  if (!(await startWithRetry(hub))) return;

  linked = true;
  dashboardHubStatus.value = 'connected';

  if (joinedChannel) {
    await join(joinedChannel);
  }

  await joinWatched();
  await joinViewerMusic();
}

// Makes the watched set equal to `channels`: new ids are joined with their classes, removed ids are left.
// A channel whose classes changed is joined again, which replaces its class set on the server.
export async function watchChannels(channels: ChannelWatch[]): Promise<void> {
  const next = new Map<string, string[]>(
    channels.map((channel) => [channel.id, channel.classes]),
  );
  const removed = [...watched.keys()].filter((id) => !next.has(id));
  const changed: ChannelWatch[] = channels.filter(
    (channel) => watched.get(channel.id)?.join(',') !== channel.classes.join(','),
  );

  watched.clear();

  for (const [id, classes] of next) {
    watched.set(id, classes);
  }

  if (!linked) return;

  for (const id of removed) {
    // The frame's own join of this channel stays; the page only drops its class set.
    if (id === joinedChannel) continue;

    await send('LeaveChannel', id);
    dashboardJoinErrors.value = dashboardJoinErrors.value.filter((error) => error.channelId !== id);
  }

  for (const channel of changed) {
    await joinWithClasses(channel.id, channel.classes);
  }
}

export async function watchChannel(channelId: string | null): Promise<void> {
  if (channelId === joinedChannel) return;

  const previous = joinedChannel;

  joinedChannel = channelId;

  if (!linked) return;

  if (previous) {
    await send('LeaveChannel', previous);
  }

  if (channelId) {
    await join(channelId);
  }
}

// The viewer pages follow one channel's queue. The server group needs no management right, only a sign-in.
export async function watchViewerMusic(channelId: string | null): Promise<void> {
  if (channelId === viewerMusicChannel) return;

  const previous = viewerMusicChannel;

  viewerMusicChannel = channelId;

  if (!linked) return;

  if (previous) {
    await send('LeaveViewerMusic', previous);
  }

  if (channelId) {
    await send('JoinViewerMusic', channelId);
  }
}

// The viewer chat follows one channel's chat lines and removals. The server group needs `chat:viewer:read` only.
export async function watchViewerChat(channelId: string | null): Promise<void> {
  if (channelId === viewerChatChannel) return;

  const previous = viewerChatChannel;

  viewerChatChannel = channelId;

  if (!linked) return;

  if (previous) {
    await send('LeaveViewerChat', previous);
  }

  if (channelId) {
    await send('JoinViewerChat', channelId);
  }
}

export async function stopDashboardHub(): Promise<void> {
  const closing = connection;

  connection = null;
  linked = false;
  joinedChannel = null;
  viewerMusicChannel = null;
  viewerChatChannel = null;
  watched.clear();
  dashboardJoinErrors.value = [];
  await closing?.stop();
  dashboardHubStatus.value = 'offline';
}

// The answer to a join or a send: errorCode is the machine-readable failure, missingScope names the absent
// permission.
export type ExternalChatAnswer = {
  success: boolean;
  error: string | null;
  errorCode: string | null;
  missingScope: string | null;
};

export type ExternalChatSendAnswer = ExternalChatAnswer;

// Opens a Twitch channel the bot does not serve; the lines arrive as ExternalChatEvent on this connection.
export async function joinTwitchChat(twitchBroadcasterId: string): Promise<ExternalChatAnswer> {
  externalChats.add(twitchBroadcasterId);

  const answer = await send<ExternalChatAnswer>('JoinTwitchChat', twitchBroadcasterId);

  return (
    answer ?? {
      success: false,
      error: 'The chat link is not up yet.',
      errorCode: null,
      missingScope: null,
    }
  );
}

export async function leaveTwitchChat(twitchBroadcasterId: string): Promise<void> {
  externalChats.delete(twitchBroadcasterId);
  await send('LeaveTwitchChat', twitchBroadcasterId);
}

// Sends one line as the signed-in viewer on their own Twitch token, never as the bot.
export async function sendTwitchChat(
  twitchBroadcasterId: string,
  message: string,
  replyToMessageId: string | null,
): Promise<ExternalChatSendAnswer> {
  const answer = await send<ExternalChatSendAnswer>(
    'SendTwitchChatMessage',
    twitchBroadcasterId,
    message,
    replyToMessageId,
  );

  return answer ?? {
    success: false,
    error: 'The chat link is not up yet.',
    errorCode: 'link_down',
    missingScope: null,
  };
}
