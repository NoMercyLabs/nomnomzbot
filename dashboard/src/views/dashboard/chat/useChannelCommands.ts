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

import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import { useCommands, type CommandListItem } from '@/api/commands';
import { useViewerCommands, type ViewerCommand } from '@/api/viewer';
import { merge } from '@/lib/array';

import { argumentOf, type ChannelCommand } from './composerSuggest';

const bareName = (name: string): string =>
  name.replace(/^!+/u, '');

const keyOf = (name: string): string =>
  bareName(name).toLowerCase();

function repliesOf(command: CommandListItem): readonly string[] {
  return merge(
    command.templateResponses ?? [],
    command.templateResponse
      ? [command.templateResponse]
      : [],
  );
}

function repliesByName(commands: readonly CommandListItem[]): Map<string, readonly string[]> {
  const entries = commands.map((command) =>
    [keyOf(command.name), repliesOf(command)] as const);

  return new Map(entries);
}

function channelCommand(
  command: ViewerCommand,
  replies: ReadonlyMap<string, readonly string[]>,
) {
  const own = replies.get(keyOf(command.name)) ?? [];

  return {
    name: bareName(command.name),
    argument: argumentOf(own),
  } as const satisfies ChannelCommand;
}

// The commands the "!" list offers: the bot names the enabled ones this person may run, and the channel's own
// replies, when this person may read them, say what each one takes. A built-in has no reply to read yet.
export function useChannelCommands(
  channelId: MaybeRefOrGetter<string | null>,
  canReadCommands: MaybeRefOrGetter<boolean>,
) {
  const runnable = useViewerCommands(channelId);
  const own = useCommands(() =>
    toValue(canReadCommands)
      ? toValue(channelId)
      : null);

  const replies = computed(() =>
    repliesByName(own.data.value ?? []));

  return computed<ChannelCommand[]>(() =>
    (runnable.data.value ?? []).map((command) =>
      channelCommand(command, replies.value)));
}
