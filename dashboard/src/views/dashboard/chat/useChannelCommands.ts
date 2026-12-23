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

import { computed, type MaybeRefOrGetter } from 'vue';

import { useViewerCommands, type ViewerCommand } from '@/api/viewer';
import { merge } from '@/lib/array';

import type { ChannelCommand } from './composerSuggest';

// One entry for every word that starts the command: its name and each alias.
function triggersOf(command: ViewerCommand): ChannelCommand[] {
  return merge([command.name], command.aliases).map((word) => ({
    name: word.replace(/^!+/u, ''),
    arguments: command.arguments,
  }));
}

// A word can be one command's name and another one's alias. The list offers each word once: the first one wins.
function oncePerWord(commands: ChannelCommand[]): ChannelCommand[] {
  const seen = new Set<string>();

  return commands.filter(({ name }) => {
    const word = name.toLowerCase();
    const fresh = !seen.has(word);

    seen.add(word);

    return fresh;
  });
}

// The commands the "!" list offers: the bot names the enabled ones this person may run and what each one takes.
export function useChannelCommands(channelId: MaybeRefOrGetter<string | null>) {
  const runnable = useViewerCommands(channelId);

  return computed<ChannelCommand[]>(() =>
    oncePerWord((runnable.data.value ?? []).flatMap(triggersOf)));
}
