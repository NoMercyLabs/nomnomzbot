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

import type { ChatEmoteEntry } from '@/api/chat';
import { emoteFrames, smallestUrl } from '@/lib/assetCards';
import { compareText } from '@/lib/order';

import type { EmojiEntry } from './emojiCatalog';
import { slashCommands } from './slashCommands';

export type SuggestionKind = 'emote' | 'emoji' | 'chatter' | 'command';

// What a channel command takes after its name, read from its replies: nothing, a user, or other words.
export type CommandArgument = 'none' | 'user' | 'text';

export type ChannelCommand = {
  // The bare word a chatter types after "!".
  name: string;
  argument: CommandArgument;
};

// The argument as the composer shows it on a command row, one word per kind.
export type ArgumentHints = Record<CommandArgument, string>;

export type Suggestion = {
  kind: SuggestionKind;
  label: string;
  insert: string;
  image: string | null;
  provider: string | null;
  // The arguments a command takes, as typed; only a command carries one.
  hint?: string;
  // An emoji's five skin-tone versions, light to dark; empty for anything without them.
  skins: readonly string[];
};

// The word being typed at the caret: ":" + 2 letters asks for emotes and emoji, "@" + 1 letter for a chatter,
// "!" + 1 letter for a channel command, and the word after a typed command for its first argument.
export type SuggestToken = {
  trigger: ':' | '@' | '/' | '!' | 'argument';
  query: string;
  start: number;
  // The command an argument belongs to; only an argument token has one.
  command?: string;
};

export const suggestionLimit = 12;

// "/" and "!" ask for a command only as the first word of the line.
const tokenPattern = /(?:^|\s)([:@])([\p{L}\p{N}_]*)$|^([/!])([\p{L}\p{N}_]*)$/u;
const argumentPattern = /^!([\p{L}\p{N}_]+) ([\p{L}\p{N}_]*)$/u;
const minimumQuery = {
  ':': 2,
  '@': 1,
  '/': 0,
  '!': 1,
  argument: 0,
} as const satisfies Record<SuggestToken['trigger'], number>;

function argumentTokenAt(head: string, caret: number) {
  const found = argumentPattern.exec(head);

  if (!found)
    return null;

  const [, command = '', query = ''] = found;

  return {
    trigger: 'argument',
    query,
    start: caret - query.length,
    command,
  } as const satisfies SuggestToken;
}

export function tokenAt(text: string, caret: number) {
  const head = text.slice(0, caret);
  const found = tokenPattern.exec(head);
  const match = found && [found[0], found[1] ?? found[3], found[2] ?? found[4]];
  const trigger = match?.[1] as Exclude<SuggestToken['trigger'], 'argument'> | undefined;
  const query = match?.[2] ?? '';

  if (!trigger)
    return argumentTokenAt(head, caret);

  if (query.length < minimumQuery[trigger])
    return null;

  return {
    trigger,
    query,
    start: caret - query.length - 1,
  } as const satisfies SuggestToken;
}

// A reply that names the argument or a target takes a user; any other argument variable takes other words.
const userVariable = /\{(?:args|target(?:\.[^}]*)?)\}/iu;
const textVariable = /\{args\.[^}]*\}/iu;

export function argumentOf(replies: readonly string[]): CommandArgument {
  if (replies.some((reply) =>
    userVariable.test(reply)))
    return 'user';

  return replies.some((reply) =>
    textVariable.test(reply))
    ? 'text'
    : 'none';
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

export function commandSuggestions(query: string): Suggestion[] {
  return slashCommands
    .filter((command) =>
      command.name.startsWith(query.toLowerCase()))
    .map((command) => ({
      kind: 'command',
      label: `/${command.name}`,
      insert: `/${command.name}`,
      hint: command.hint,
      image: null,
      provider: null,
      skins: [],
    }));
}

// The "!" list: the commands whose name starts with the query, A to Z, each with the argument it takes.
export function channelCommandSuggestions(
  commands: readonly ChannelCommand[],
  query: string,
  hints: ArgumentHints,
): Suggestion[] {
  return commands
    .filter((command) =>
      command.name.toLowerCase().startsWith(query.toLowerCase()))
    .sort((a, b) =>
      compareText(a.name, b.name))
    .slice(0, suggestionLimit)
    .map((command) => ({
      kind: 'command',
      label: `!${command.name}`,
      insert: `!${command.name}`,
      hint: hints[command.argument],
      image: null,
      provider: null,
      skins: [],
    }));
}

// The names after a user-taking command: the chatters for the word typed, or all in the given order when none is.
export function argumentSuggestions(
  commands: readonly ChannelCommand[],
  command: string,
  names: readonly string[],
  query: string,
): Suggestion[] {
  const taken = commands.find((candidate) =>
    candidate.name.toLowerCase() === command.toLowerCase());

  return taken?.argument === 'user'
    ? chatterSuggestions(names, query)
    : [];
}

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
