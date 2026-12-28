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

import type { MassBanBatch } from '@/api/massBanLists';
import { byText, newestFirst } from '@/lib/order';

// What a list does now. `nothingHeld`: no account was banned or restricted by it, and none still waits.
export type MassBanListState =
  'takingBack' |
  'takeBackFailed' |
  'takenBack' |
  'standing' |
  'nothingHeld';

// One account the platform refused in one channel, with the reason it gave.
export type MassBanRefusal = {
  key: string;
  account: string;
  channel: string;
  refused: 'ban' | 'lift';
  reason: string | null;
};

// One mass ban as the moderator made it: the bot keeps a batch per channel, this is all of them together.
export type MassBanList = {
  key: string;
  // Any batch of the list; the bot takes the whole list back by it.
  batchId: string;
  requestedBy: string;
  startedByYou: boolean;
  requestedAt: string;
  channels: string[];
  state: MassBanListState;
  held: number;
  waiting: number;
  total: number;
  refusals: MassBanRefusal[];
};

type Target = MassBanBatch['targets'][number];

// The notes the bot leaves on an account it freed because the list was taken back (MassBanTargetMark on the server).
const takenBackNotes = ['taken_back', 'on_another_list'] as const satisfies readonly string[];

function wasTakenBack(target: Target): boolean {
  return target.status === 'free' && takenBackNotes.some((note) => note === target.error);
}

function sumOf(batches: readonly MassBanBatch[], read: (batch: MassBanBatch) => number): number {
  return batches.reduce((sum, batch) => sum + read(batch), 0);
}

function stateOf(batches: readonly MassBanBatch[], stillCounting: number): MassBanListState {
  const targets = batches.flatMap((batch) => batch.targets);

  if (targets.some((target) => target.status === 'taking_back'))
    return 'takingBack';

  if (targets.some((target) => target.status === 'take_back_failed'))
    return 'takeBackFailed';

  if (targets.some(wasTakenBack))
    return 'takenBack';

  return stillCounting > 0
    ? 'standing'
    : 'nothingHeld';
}

function refusedAction(target: Target): MassBanRefusal['refused'] | undefined {
  if (target.status === 'take_back_failed')
    return 'lift';

  return target.status === 'failed'
    ? 'ban'
    : undefined;
}

function refusalsOf(batch: MassBanBatch): MassBanRefusal[] {
  return batch.targets.flatMap((target) => {
    const refused = refusedAction(target);

    if (refused === undefined)
      return [];

    return [{
      key: `${batch.batchId}:${target.twitchUserId}`,
      account: target.twitchUserId,
      channel: batch.channelLogin,
      refused,
      reason: target.error ?? null,
    }];
  });
}

const byChannel = byText((refusal: MassBanRefusal) => refusal.channel);
const byAccount = byText((refusal: MassBanRefusal) => refusal.account);

function listOf(key: string, first: MassBanBatch, batches: readonly MassBanBatch[]) {
  const held = sumOf(batches, (batch) =>
    Number(batch.banned));
  const waiting = sumOf(batches, (batch) =>
    Number(batch.waiting) + Number(batch.retrying));
  const channels = batches.map((batch) => batch.channelLogin);

  return {
    key,
    batchId: first.batchId,
    requestedBy: first.requestedBy,
    startedByYou: first.startedByYou,
    requestedAt: first.requestedAt,
    channels: channels.sort(byText((channel: string) => channel)),
    state: stateOf(batches, held + waiting),
    held,
    waiting,
    total: sumOf(batches, (batch) =>
      Number(batch.total)),
    refusals: batches
      .flatMap(refusalsOf)
      .sort((left, right) => byChannel(left, right) || byAccount(left, right)),
  } as const satisfies MassBanList;
}

// One request gives every batch the same moment, so the moment and the moderator together name the list.
export function massBanListsOf(batches: readonly MassBanBatch[]): MassBanList[] {
  const groups = new Map<string, [MassBanBatch, ...MassBanBatch[]]>();

  for (const batch of batches) {
    const key = `${batch.requestedAt}|${batch.requestedBy}`;
    const group = groups.get(key);

    if (group === undefined) {
      groups.set(key, [batch]);
    } else {
      group.push(batch);
    }
  }

  return [...groups]
    .map(([key, group]) => listOf(key, group[0], group))
    .sort(newestFirst((list: MassBanList) => list.requestedAt));
}
