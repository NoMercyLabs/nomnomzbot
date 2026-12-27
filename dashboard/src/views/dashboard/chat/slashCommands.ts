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

import type { BanInput, ChatLine, TimeoutInput, UnbanInput, WhisperInput } from '@/api/chat';
import type { ChatIdentity } from '@/api/chatIdentity';
import {
  TwitchUserNotFoundError,
  type CommunityMember,
  type ModeratorChange,
  type TwitchViewer,
  type VipChange,
} from '@/api/community';
import type { StreamMarker } from '@/api/liveOps';
import type { ChatModeChange, ChatSettings } from '@/api/modTools';
import type { ShoutoutInput } from '@/api/people';
import type { Commercial } from '@/api/schedule';
import type { CommandArgument } from '@/api/viewer';
import { channelReaches, twitchChannelReaches } from '@/components/layout/profile/profileRoles';
import { personKey, personOn, type PersonRef } from '@/lib/person';

// The calls the commands make, one per dashboard hook; the send box hands in the mutations it holds. Each one
// reaches Twitch through the server, with the same permission check as its own dashboard page.
export type SlashActions = {
  ban: (input: BanInput) => Promise<void>;
  unban: (input: UnbanInput) => Promise<void>;
  timeout: (input: TimeoutInput) => Promise<void>;
  remove: (messageId: string) => Promise<void>;
  lookup: (login: string) => Promise<TwitchViewer>;
  chatModes: (change: ChatModeChange) => Promise<ChatSettings>;
  clear: () => Promise<void>;
  raid: (targetTwitchBroadcasterId: string) => Promise<void>;
  unraid: () => Promise<void>;
  shoutout: (input: ShoutoutInput) => Promise<string>;
  moderator: (change: ModeratorChange) => Promise<void>;
  vip: (change: VipChange) => Promise<CommunityMember | null>;
  commercial: (lengthSeconds: number) => Promise<Commercial | null>;
  marker: (description: string | null) => Promise<StreamMarker | null>;
  announce: (message: string) => Promise<void>;
  bot: (message: string) => Promise<void>;
  color: (color: string) => Promise<ChatIdentity | null>;
  whisper: (input: WhisperInput) => Promise<void>;
};

// One chatter the commands can name: who it is, the names it answers to, and its latest message.
export type SlashTarget = {
  person: PersonRef;
  username: string;
  displayName: string;
  lastMessageId: string;
};

// A person a command acts on: someone in this chat, or a Twitch account found by its login.
type SlashPerson = Pick<SlashTarget, 'person' | 'displayName'>;

// A ban the ban dialog is asked to confirm: from a chat line's menu, or from "/ban" in the send box.
export type BanRequest = {
  userId: string;
  displayName: string;
  reason: string | null;
};

// A reason is an i18n key under dashboard.chat.composer.slash.reason, with its values.
export type SlashReason = {
  key:
    | 'unknownCommand' |
    'missingTarget' |
    'missingText' |
    'badNumber' |
    'unknownTarget' |
    'unreachable' |
    'sameName' |
    'failed';
  params: Record<string, string | number>;
};

type SlashOutcome =
  | { done: true; params: Record<string, string> } |
  { done: false; reason: SlashReason };

type SlashContext = {
  command: string;
  words: readonly string[];
  targets: readonly SlashTarget[];
  actions: SlashActions;
  channelPlatform: string | null;
};

type SlashCommand = {
  name: string;
  // Named by the words under dashboard.chat.composer.argument, so the list shows them in the reader's language.
  takes: readonly CommandArgument[];
  run: (context: SlashContext) => Promise<SlashOutcome>;
};

function takesWord(name: string, required: boolean) {
  return {
    kind: 'text',
    name,
    required,
    options: [],
  } as const satisfies CommandArgument;
}

const needs = (name: string) =>
  takesWord(name, true);

// A person in this chat or a live channel: the box offers a list for it.
const needsListed = (kind: 'user' | 'channel') =>
  ({ ...takesWord(kind, true), kind }) as const satisfies CommandArgument;

const maybe = (name: string) =>
  takesWord(name, false);

type NumberRange = { min: number; max: number };

const timeoutRange = { min: 1, max: 1_209_600 } as const satisfies NumberRange;
const slowRange = { min: 3, max: 120 } as const satisfies NumberRange;
const followersRange = { min: 0, max: 129_600 } as const satisfies NumberRange;
const commercialRange = { min: 1, max: 180 } as const satisfies NumberRange;

const defaultTimeoutSeconds = 600;
const defaultSlowSeconds = 30;
const defaultCommercialSeconds = 30;

// Twitch's /followers takes a plain number of minutes, or a number with one of these units.
const minutesPerUnit = {
  m: 1,
  h: 60,
  d: 1_440,
  w: 10_080,
} as const satisfies Record<string, number>;

function done(params: Record<string, string> = {}) {
  return { done: true, params } as const satisfies SlashOutcome;
}

function refuse(key: SlashReason['key'], params: SlashReason['params']) {
  return { done: false, reason: { key, params } } as const satisfies SlashOutcome;
}

function textOf(words: readonly string[]): string | null {
  const text = words.join(' ');

  return text === ''
    ? null
    : text;
}

function inRange(value: number, range: NumberRange): number | null {
  return Number.isInteger(value) && value >= range.min && value <= range.max
    ? value
    : null;
}

function numberOf(word: string | undefined, fallback: number, range: NumberRange): number | null {
  return word === undefined
    ? fallback
    : inRange(Number(word), range);
}

function isMinuteUnit(unit: string): unit is keyof typeof minutesPerUnit {
  return Object.hasOwn(minutesPerUnit, unit);
}

function minutesOf(word: string | undefined): number | null {
  const match = /^(\d+)([a-z]+)?$/u.exec(word ?? '0');
  const unit = match?.[2] ?? 'm';

  if (!match || !isMinuteUnit(unit))
    return null;

  return inRange(Number(match[1]) * minutesPerUnit[unit], followersRange);
}

function nameIn(words: readonly string[]): string {
  return (words[0] ?? '').replace(/^@/u, '');
}

// More than one, when people on two platforms have the same name.
function chattersNamed(name: string, targets: readonly SlashTarget[]): SlashTarget[] {
  const wanted = name.toLowerCase();

  return targets.filter((target) =>
    target.username.toLowerCase() === wanted || target.displayName.toLowerCase() === wanted);
}

function findChatters(name: string, { targets }: SlashContext): Promise<SlashTarget[]> {
  return Promise.resolve(chattersNamed(name, targets));
}

// An unknown login is no person.
async function findOnTwitch(name: string, { actions }: SlashContext): Promise<SlashPerson[]> {
  try {
    const viewer = await actions.lookup(name);

    return [{ person: personOn('twitch', viewer.id), displayName: viewer.displayName }];
  } catch (error) {
    if (error instanceof TwitchUserNotFoundError)
      return [];

    throw error;
  }
}

// Whoever is in this chat goes first, reachable or not: a Kick name must not become a Twitch stranger.
async function findPeople(name: string, context: SlashContext): Promise<SlashPerson[]> {
  const chatters = chattersNamed(name, context.targets);

  return chatters.length > 0
    ? chatters
    : findOnTwitch(name, context);
}

type Find<P extends SlashPerson> = (name: string, context: SlashContext) => Promise<P[]>;
type Reaches = (channelPlatform: string | null, person: PersonRef) => boolean;

// Runs a command on the one person named first, found the way `find` looks and only when `reaches` allows it.
async function actOn<P extends SlashPerson, T>(
  context: SlashContext,
  find: Find<P>,
  reaches: Reaches,
  act: (target: P) => Promise<T>,
): Promise<SlashOutcome> {
  const { command, channelPlatform } = context;
  const name = nameIn(context.words);

  if (name === '')
    return refuse('missingTarget', { name: command });

  const [target, ...namesakes] = await find(name, context);

  if (!target)
    return refuse('unknownTarget', { name });

  if (namesakes.length > 0)
    return refuse('sameName', { name });

  if (!reaches(channelPlatform, target.person))
    return refuse('unreachable', { command, name });

  await act(target);

  return done({ name: target.displayName });
}

function onPerson<T>(context: SlashContext, act: (person: PersonRef) => Promise<T>) {
  return actOn(context, findPeople, channelReaches, ({ person }) =>
    act(person));
}

function onTwitchPerson<T>(
  context: SlashContext,
  act: (person: PersonRef, name: string) => Promise<T>,
) {
  return actOn(context, findPeople, twitchChannelReaches, ({ person, displayName }) =>
    act(person, displayName));
}

const anywhere: Reaches = () => true;

function chatMode(name: string, change: ChatModeChange) {
  return {
    name,
    takes: [],
    run: async ({ actions }) => {
      await actions.chatModes(change);

      return done();
    },
  } as const satisfies SlashCommand;
}

// Every Twitch chat command the send box runs, grouped: people, chat modes, then the channel.
const commands = [
  {
    name: 'ban',
    takes: [needsListed('user'), maybe('reason')],
    // Only people in this chat: the send box asks the ban dialog to confirm them.
    run: (context) =>
      actOn(context, findChatters, channelReaches, ({ person }) =>
        context.actions.ban({
          targetUserId: person.id,
          scope: 'this_channel',
          reason: textOf(context.words.slice(1)),
        })),
  },
  {
    name: 'unban',
    takes: [needsListed('user')],
    run: (context) =>
      onPerson(context, (person) =>
        context.actions.unban({ targetUserId: person.id, scope: 'this_channel' })),
  },
  {
    name: 'timeout',
    takes: [needsListed('user'), maybe('seconds'), maybe('reason')],
    run: async (context) => {
      const seconds = numberOf(context.words[1], defaultTimeoutSeconds, timeoutRange);

      if (seconds === null)
        return refuse('badNumber', timeoutRange);

      return onPerson(context, (person) =>
        context.actions.timeout({
          targetUserId: person.id,
          durationSeconds: seconds,
          reason: textOf(context.words.slice(2)),
        }));
    },
  },
  {
    name: 'untimeout',
    takes: [needsListed('user')],
    run: (context) =>
      onPerson(context, (person) =>
        context.actions.unban({ targetUserId: person.id, scope: 'this_channel' })),
  },
  {
    name: 'delete',
    takes: [needsListed('user')],
    // It takes the latest line of a chatter, so it needs someone in this chat, on any platform.
    run: (context) =>
      actOn(context, findChatters, anywhere, ({ lastMessageId }) =>
        context.actions.remove(lastMessageId)),
  },
  {
    name: 'mod',
    takes: [needsListed('user')],
    run: (context) =>
      onTwitchPerson(context, (person) =>
        context.actions.moderator({ person, moderator: true })),
  },
  {
    name: 'unmod',
    takes: [needsListed('user')],
    run: (context) =>
      onTwitchPerson(context, (person) =>
        context.actions.moderator({ person, moderator: false })),
  },
  {
    name: 'vip',
    takes: [needsListed('user')],
    run: (context) =>
      onTwitchPerson(context, (person, name) =>
        context.actions.vip({
          person,
          name,
          vip: true,
        })),
  },
  {
    name: 'unvip',
    takes: [needsListed('user')],
    run: (context) =>
      onTwitchPerson(context, (person, name) =>
        context.actions.vip({
          person,
          name,
          vip: false,
        })),
  },
  {
    name: 'shoutout',
    takes: [needsListed('user')],
    run: (context) =>
      onTwitchPerson(context, (person) =>
        context.actions.shoutout({ targetTwitchUserId: person.id })),
  },
  {
    name: 'w',
    takes: [needsListed('user'), needs('message')],
    run: async (context) => {
      const message = textOf(context.words.slice(1));

      if (message === null)
        return refuse('missingText', { name: context.command });

      return onTwitchPerson(context, (person) =>
        context.actions.whisper({ toTwitchUserId: person.id, message }));
    },
  },
  {
    name: 'slow',
    takes: [maybe('seconds')],
    run: async ({ words, actions }) => {
      const seconds = numberOf(words[0], defaultSlowSeconds, slowRange);

      if (seconds === null)
        return refuse('badNumber', slowRange);

      await actions.chatModes({ slowMode: true, slowModeDelay: seconds });

      return done({ seconds: String(seconds) });
    },
  },
  chatMode('slowoff', { slowMode: false }),
  {
    name: 'followers',
    takes: [maybe('duration')],
    run: async ({ words, actions }) => {
      const minutes = minutesOf(words[0]);

      if (minutes === null)
        return refuse('badNumber', followersRange);

      await actions.chatModes({ followersOnly: true, followersOnlyDuration: minutes });

      return done({ minutes: String(minutes) });
    },
  },
  chatMode('followersoff', { followersOnly: false }),
  chatMode('subscribers', { subscriberOnly: true }),
  chatMode('subscribersoff', { subscriberOnly: false }),
  chatMode('emoteonly', { emotesOnly: true }),
  chatMode('emoteonlyoff', { emotesOnly: false }),
  chatMode('uniquechat', { uniqueChatMode: true }),
  chatMode('uniquechatoff', { uniqueChatMode: false }),
  {
    name: 'clear',
    takes: [],
    run: async ({ actions }) => {
      await actions.clear();

      return done();
    },
  },
  {
    name: 'announce',
    takes: [needs('message')],
    run: async ({ command, words, actions }) => {
      const message = textOf(words);

      if (message === null)
        return refuse('missingText', { name: command });

      await actions.announce(message);

      return done();
    },
  },
  // One message from the channel's own bot account; the server refuses it for anyone but its broadcaster.
  {
    name: 'bot',
    takes: [needs('message')],
    run: async ({ command, words, actions }) => {
      const message = textOf(words);

      if (message === null)
        return refuse('missingText', { name: command });

      await actions.bot(message);

      return done();
    },
  },
  {
    name: 'color',
    takes: [needs('color')],
    run: async ({ command, words, actions }) => {
      const color = words[0];

      if (color === undefined)
        return refuse('missingText', { name: command });

      await actions.color(color);

      return done({ color });
    },
  },
  {
    name: 'raid',
    takes: [needsListed('channel')],
    // It names a Twitch channel, not a chatter, so the names in this chat do not count.
    run: (context) =>
      actOn(context, findOnTwitch, twitchChannelReaches, ({ person }) =>
        context.actions.raid(person.id)),
  },
  {
    name: 'unraid',
    takes: [],
    run: async ({ actions }) => {
      await actions.unraid();

      return done();
    },
  },
  {
    name: 'commercial',
    takes: [maybe('seconds')],
    run: async ({ words, actions }) => {
      const seconds = numberOf(words[0], defaultCommercialSeconds, commercialRange);

      if (seconds === null)
        return refuse('badNumber', commercialRange);

      await actions.commercial(seconds);

      return done({ seconds: String(seconds) });
    },
  },
  {
    name: 'marker',
    takes: [maybe('description')],
    run: async ({ words, actions }) => {
      await actions.marker(textOf(words));

      return done();
    },
  },
] as const satisfies readonly SlashCommand[];

export type SlashCommandName = (typeof commands)[number]['name'];

// What the "/" suggestions list: each command's name and the arguments it takes.
export const slashCommands = commands.map(({ name, takes }) => ({ name, takes }));

export type SlashResult =
  | {
    done: true;
    key: SlashCommandName;
    params: Record<string, string>;
  } |
  {
    done: false;
    reason: SlashReason;
    // The platform's answer when a call was refused, so the send box can say why in its words.
    error?: Error;
  };

export function isSlashLine(text: string): boolean {
  return text.startsWith('/');
}

// The people a slash command can name: each chatter once, with the newest real chat line for /delete. The lines
// run oldest first, so the walk goes from the end and keeps the first id it meets per user.
export function buildSlashTargets(lines: readonly ChatLine[]): SlashTarget[] {
  const byPerson = new Map<string, SlashTarget>();

  for (const line of [...lines].reverse()) {
    const isChat = (line.kind === undefined || line.kind === 'message') && !line.removed;
    const isPerson = !line.botReplyKind;
    const person = personOn(line.provider, line.userId);
    const key = personKey(person);

    if (isChat && isPerson && !byPerson.has(key)) {
      byPerson.set(key, {
        person,
        username: line.username,
        displayName: line.displayName,
        lastMessageId: line.id,
      });
    }
  }

  return [...byPerson.values()];
}

function splitLine(text: string) {
  const [head = '', ...words] = text.slice(1).trim().split(/\s+/u);

  return { name: head.toLowerCase(), words };
}

function commandNamed(name: string) {
  return commands.find((command) =>
    command.name === name);
}

// True only for the names this send box runs. Any other "/" text (/me, /shrug) is ordinary chat and goes to
// the send call as before.
export function isInterceptedSlash(text: string): boolean {
  return isSlashLine(text) && commandNamed(splitLine(text).name) !== undefined;
}

// "/ban <chatter> [reason]" asks the ban dialog to confirm the one chatter it can reach; any other line asks
// nothing, and runSlash says why.
export function askedBan(
  text: string,
  targets: readonly SlashTarget[],
  channelPlatform: string | null,
): BanRequest | null {
  const { name, words } = splitLine(text);

  if (!isSlashLine(text) || name !== 'ban')
    return null;

  const [target, ...namesakes] = chattersNamed(nameIn(words), targets);

  if (!target || namesakes.length > 0 || !channelReaches(channelPlatform, target.person))
    return null;

  return {
    userId: target.person.id,
    displayName: target.displayName,
    reason: textOf(words.slice(1)),
  };
}

// Runs one slash line. It always answers with a result and never throws, so the caller has no path that sends the
// line as chat.
export async function runSlash(
  text: string,
  targets: readonly SlashTarget[],
  actions: SlashActions,
  channelPlatform: string | null,
): Promise<SlashResult> {
  const { name, words } = splitLine(text);
  const command = commandNamed(name);

  if (!command)
    return { done: false, reason: { key: 'unknownCommand', params: { name } } };

  try {
    const outcome = await command.run({
      command: command.name,
      words,
      targets,
      actions,
      channelPlatform,
    });

    return outcome.done
      ? {
          done: true,
          key: command.name,
          params: outcome.params,
        }
      : outcome;
  } catch (error) {
    const reason = { key: 'failed', params: { name: command.name } } as const satisfies SlashReason;

    return error instanceof Error
      ? {
          done: false,
          reason,
          error,
        }
      : { done: false, reason };
  }
}
