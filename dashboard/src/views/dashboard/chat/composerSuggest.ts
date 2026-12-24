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

import type { ChannelSearch } from '@/api/channels';
import type { ChatEmoteEntry } from '@/api/chat';
import type { CommandArgument, CommandArgumentOption } from '@/api/viewer';
import { merge } from '@/lib/array';
import { emoteFrames, smallestUrl } from '@/lib/assetCards';
import { numberOrNull } from '@/lib/number';
import { compareText } from '@/lib/order';

import type { EmojiEntry } from './emojiCatalog';
import { slashCommands } from './slashCommands';

export type SuggestionKind = 'emote' | 'emoji' | 'chatter' | 'command' | 'choice' | 'channel';

export type ChannelCommand = {
  // The bare word a chatter types after "!".
  name: string;
  arguments: readonly CommandArgument[];
};

// What a command or an option takes, as one short line on its row.
export type HintOf = (taken: readonly CommandArgument[]) => string;

// The argument the caret is at, the word typed for it so far and where that word starts.
export type ArgumentStep = {
  argument: CommandArgument;
  query: string;
  start: number;
};

export type Suggestion = {
  kind: SuggestionKind;
  label: string;
  insert: string;
  image: string | null;
  provider: string | null;
  // The arguments a command or an option takes, as typed; the other kinds carry none.
  hint?: string;
  // How many watch a live channel now; the hint of such a row is what it streams.
  viewers?: number | null;
  // An emoji's five skin-tone versions, light to dark; empty for anything without them.
  skins: readonly string[];
};

// The word being typed at the caret: ":" + 2 letters asks for emotes and emoji, "@" + 1 letter for a chatter,
// "/" and "!" alone for every command, and a word after a typed command for a user or a choice it takes.
export type SuggestToken = {
  trigger: ':' | '@' | '/' | '!' | 'argument';
  query: string;
  start: number;
};

export const suggestionLimit = 12;

// "/" and "!" ask for a command only as the first word of the line.
const tokenPattern = /(?:^|\s)([:@])([\p{L}\p{N}_]*)$|^([/!])([\p{L}\p{N}_]*)$/u;
const commandLinePattern = /^([/!])([\p{L}\p{N}_]+)\s+(.*)$/su;
const slashLines = slashCommands.map(({ name, takes }) => ({ name, arguments: takes }));
const minimumQuery = {
  ':': 2,
  '@': 1,
  '/': 0,
  '!': 0,
} as const satisfies Record<Exclude<SuggestToken['trigger'], 'argument'>, number>;

export function tokenAt(text: string, caret: number) {
  const head = text.slice(0, caret);
  const found = tokenPattern.exec(head);
  const match = found && [found[0], found[1] ?? found[3], found[2] ?? found[4]];
  const trigger = match?.[1] as Exclude<SuggestToken['trigger'], 'argument'> | undefined;
  const query = match?.[2] ?? '';

  if (!trigger || query.length < minimumQuery[trigger])
    return null;

  return {
    trigger,
    query,
    start: caret - query.length - 1,
  } as const satisfies SuggestToken;
}

// What is left to type after one more word: an option brings its own arguments.
function afterWord(left: readonly CommandArgument[], word: string): readonly CommandArgument[] {
  const [argument, ...rest] = left;
  const option = argument?.options.find((candidate) =>
    candidate.value.toLowerCase() === word.toLowerCase());

  return merge(option?.arguments ?? [], rest);
}

export function argumentStepAt(
  commands: readonly ChannelCommand[],
  text: string,
  caret: number,
): ArgumentStep | null {
  const [, mark, name = '', line = ''] = commandLinePattern.exec(text.slice(0, caret)) ?? [];
  const known = mark === '/'
    ? slashLines
    : commands;
  const command = known.find((candidate) =>
    candidate.name.toLowerCase() === name.toLowerCase());

  const words = line.split(/\s+/u);
  const query = words.at(-1) ?? '';
  const [argument] = words.slice(0, -1).reduce(afterWord, command?.arguments ?? []);

  return argument
    ? {
        argument,
        query,
        start: caret - query.length,
      }
    : null;
}

// As the Twitch and 7TV composers rank: a match at the start first, then the shorter word, then A to Z.
function rankBy(query: string): (a: string, b: string) => number {
  const lower = query.toLowerCase();
  const starts = (word: string): number =>
    Number(word.toLowerCase().startsWith(lower));

  return (a, b) =>
    starts(b) - starts(a) || a.length - b.length || compareText(a, b);
}

function holds(word: string, query: string): boolean {
  return word.toLowerCase().includes(query.toLowerCase());
}

export function emoteSuggestion(emote: ChatEmoteEntry) {
  const frames = emoteFrames(emote);

  return {
    kind: 'emote',
    label: emote.code,
    insert: emote.code,
    image: frames['2'] ?? smallestUrl(frames) ?? null,
    provider: emote.provider,
    skins: [],
  } as const satisfies Suggestion;
}

export function emojiSuggestion(entry: EmojiEntry, code = entry.shortcodes[0]) {
  return {
    kind: 'emoji',
    label: `:${code}:`,
    insert: entry.glyph,
    image: null,
    provider: null,
    skins: entry.skins,
  } as const satisfies Suggestion;
}

export function emoteSuggestions(
  emotes: readonly ChatEmoteEntry[],
  query: string,
  limit = suggestionLimit,
): Suggestion[] {
  const rank = rankBy(query);

  return emotes
    .filter((emote) =>
      holds(emote.code, query))
    .sort((a, b) =>
      rank(a.code, b.code))
    .slice(0, limit)
    .map(emoteSuggestion);
}

// A short code that holds the query wins; a tag that holds it ("love" for the heart) shows the first short code.
function emojiCode(
  entry: EmojiEntry,
  query: string,
  rank: (a: string, b: string) => number,
): string | undefined {
  const code = entry.shortcodes.filter((shortcode) =>
    holds(shortcode, query)).sort(rank)[0];

  if (code)
    return code;

  return entry.tags.some((tag) =>
    holds(tag, query))
    ? entry.shortcodes[0]
    : undefined;
}

export function emojiSuggestions(
  emoji: readonly EmojiEntry[],
  query: string,
  limit = suggestionLimit,
): Suggestion[] {
  const rank = rankBy(query);
  const hits = emoji.flatMap((entry) => {
    const code = emojiCode(entry, query, rank);

    return code
      ? [{ entry, code }]
      : [];
  });

  return hits
    .sort((a, b) =>
      rank(a.code, b.code))
    .slice(0, limit)
    .map(({ entry, code }) =>
      emojiSuggestion(entry, code));
}

// The "/" list. "/bot" is in it only for a caller who may send as the channel's own bot.
export function commandSuggestions(
  query: string,
  canSendAsBot: boolean,
  hintOf: HintOf,
): Suggestion[] {
  return slashCommands
    .filter(({ name }) =>
      name.startsWith(query.toLowerCase()) && (canSendAsBot || name !== 'bot'))
    .map((command) => ({
      kind: 'command',
      label: `/${command.name}`,
      insert: `/${command.name}`,
      hint: hintOf(command.takes),
      image: null,
      provider: null,
      skins: [],
    }));
}

// The "!" list: the commands whose name starts with the query, A to Z, each with the arguments it takes.
export function channelCommandSuggestions(
  commands: readonly ChannelCommand[],
  query: string,
  hintOf: HintOf,
): Suggestion[] {
  return commands
    .filter((command) =>
      command.name.toLowerCase().startsWith(query.toLowerCase()))
    .sort((a, b) =>
      compareText(a.name, b.name))
    .map((command) => ({
      kind: 'command',
      label: `!${command.name}`,
      insert: `!${command.name}`,
      hint: hintOf(command.arguments),
      image: null,
      provider: null,
      skins: [],
    }));
}

// The options of a choice in the order the command gives them, each with what it takes next.
export function choiceSuggestions(
  options: readonly CommandArgumentOption[],
  query: string,
  hintOf: HintOf,
): Suggestion[] {
  return options
    .filter((option) =>
      option.value.toLowerCase().startsWith(query.toLowerCase()))
    .map((option) => ({
      kind: 'choice',
      label: option.value,
      insert: option.value,
      hint: hintOf(option.arguments),
      image: null,
      provider: null,
      skins: [],
    }));
}

// The live channels in the order the bot gives them. While the answer for the last letters is still on its way,
// the earlier one shows only the channels that hold them.
export function liveChannelSuggestions(
  channels: readonly ChannelSearch[],
  query: string,
  answered: boolean,
): Suggestion[] {
  return channels
    .filter(({ login, displayName }) =>
      answered || holds(login, query) || holds(displayName, query))
    .map((channel) => ({
      kind: 'channel',
      label: channel.displayName,
      insert: channel.login,
      hint: channel.gameName ?? '',
      viewers: numberOrNull(channel.viewerCount),
      image: channel.thumbnailUrl ?? null,
      provider: null,
      skins: [],
    }));
}

// The chatters for the letters typed, or all in the given order when there are none.
export function chatterSuggestions(names: readonly string[], query: string): Suggestion[] {
  const hits = names.filter((name) =>
    holds(name, query));

  return (query === ''
    ? hits
    : hits.sort(rankBy(query)))
    .slice(0, suggestionLimit)
    .map((name) => ({
      kind: 'chatter',
      label: name,
      insert: `@${name}`,
      image: null,
      provider: null,
      skins: [],
    }));
}
