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
import { personOn } from '@/lib/person';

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

// One chatter the commands can name: the target's id, the names it answers to, and its latest message.
export type SlashTarget = {
  userId: string;
  username: string;
  displayName: string;
  lastMessageId: string;
};

// A person a command acts on: someone in this chat, or a Twitch account found by its login.
type SlashPerson = Pick<SlashTarget, 'userId' | 'displayName'>;

// A ban the ban dialog is asked to confirm: from a chat line's menu, or from "/ban" in the send box.
export type BanRequest = {
  userId: string;
  displayName: string;
  reason: string | null;
};

// A reason is an i18n key under dashboard.chat.composer.slash.reason, with its values.
export type SlashReason = {
  key: 'unknownCommand' | 'missingTarget' | 'missingText' | 'badNumber' | 'unknownTarget' | 'failed';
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

export function findTarget(targets: readonly SlashTarget[], name: string): SlashTarget | undefined {
  const wanted = name.toLowerCase();

  return targets.find((target) =>
    target.username.toLowerCase() === wanted || target.displayName.toLowerCase() === wanted);
}

function nameIn(context: SlashContext): string {
  return (context.words[0] ?? '').replace(/^@/u, '');
}

function findChatter(name: string, context: SlashContext): Promise<SlashTarget | null> {
  return Promise.resolve(findTarget(context.targets, name) ?? null);
}

// Someone in this chat first; anyone else is asked of Twitch by login. An unknown login is no person.
async function findPerson(name: string, context: SlashContext): Promise<SlashPerson | null> {
  const chatter = findTarget(context.targets, name);

  if (chatter)
    return chatter;

  try {
    const viewer = await context.actions.lookup(name);

    return { userId: viewer.id, displayName: viewer.displayName };
  } catch (error) {
    if (error instanceof TwitchUserNotFoundError)
      return null;

    throw error;
  }
}

// Runs a command on the person named first, found the way `find` looks.
async function actOn<P extends SlashPerson, T>(
  context: SlashContext,
  find: (name: string, context: SlashContext) => Promise<P | null>,
  act: (person: P) => Promise<T>,
): Promise<SlashOutcome> {
  const name = nameIn(context);

  if (name === '')
    return refuse('missingTarget', { name: context.command });

  const person = await find(name, context);

  if (!person)
    return refuse('unknownTarget', { name });

  await act(person);

  return done({ name: person.displayName });
}

function onPerson<T>(context: SlashContext, act: (person: SlashPerson) => Promise<T>) {
  return actOn(context, findPerson, act);
}

// Only people in this chat: /ban goes through the confirm dialog, and /delete needs their latest line.
function onChatter<T>(context: SlashContext, act: (person: SlashTarget) => Promise<T>) {
  return actOn(context, findChatter, act);
}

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
    run: (context) =>
      onChatter(context, (person) =>
        context.actions.ban({
          targetUserId: person.userId,
          scope: 'this_channel',
          reason: textOf(context.words.slice(1)),
        })),
  },
  {
    name: 'unban',
    takes: [needsListed('user')],
    run: (context) =>
      onPerson(context, (person) =>
        context.actions.unban({ targetUserId: person.userId, scope: 'this_channel' })),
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
          targetUserId: person.userId,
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
        context.actions.unban({ targetUserId: person.userId, scope: 'this_channel' })),
  },
  {
    name: 'delete',
    takes: [needsListed('user')],
    run: (context) =>
      onChatter(context, (person) =>
        context.actions.remove(person.lastMessageId)),
  },
  {
    name: 'mod',
    takes: [needsListed('user')],
    run: (context) =>
      onPerson(context, (person) =>
        context.actions.moderator({ person: personOn('twitch', person.userId), moderator: true })),
  },
  {
    name: 'unmod',
    takes: [needsListed('user')],
    run: (context) =>
      onPerson(context, (person) =>
        context.actions.moderator({ person: personOn('twitch', person.userId), moderator: false })),
  },
  {
    name: 'vip',
    takes: [needsListed('user')],
    run: (context) =>
      onPerson(context, (person) =>
        context.actions.vip({ person: personOn('twitch', person.userId), vip: true })),
  },
  {
    name: 'unvip',
    takes: [needsListed('user')],
    run: (context) =>
      onPerson(context, (person) =>
        context.actions.vip({ person: personOn('twitch', person.userId), vip: false })),
  },
  {
    name: 'shoutout',
    takes: [needsListed('user')],
    run: (context) =>
      onPerson(context, (person) =>
        context.actions.shoutout({ targetTwitchUserId: person.userId })),
  },
  {
    name: 'w',
    takes: [needsListed('user'), needs('message')],
    run: async (context) => {
      const message = textOf(context.words.slice(1));

      if (message === null)
        return refuse('missingText', { name: context.command });

      return onPerson(context, (person) =>
        context.actions.whisper({ toTwitchUserId: person.userId, message }));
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
    run: (context) =>
      onPerson(context, (person) =>
        context.actions.raid(person.userId)),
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
  const byUser = new Map<string, SlashTarget>();

  for (const line of [...lines].reverse()) {
    const isChat = (line.kind === undefined || line.kind === 'message') && !line.removed;
    const isPerson = !line.botReplyKind;

    if (isChat && isPerson && !byUser.has(line.userId)) {
      byUser.set(line.userId, {
        userId: line.userId,
        username: line.username,
        displayName: line.displayName,
        lastMessageId: line.id,
      });
    }
  }

  return [...byUser.values()];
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

// "/ban <chatter> [reason]" asks the ban dialog to confirm; any other line asks nothing.
export function askedBan(text: string, targets: readonly SlashTarget[]): BanRequest | null {
  const { name, words } = splitLine(text);
  const target = findTarget(targets, (words[0] ?? '').replace(/^@/u, ''));

  if (!isSlashLine(text) || name !== 'ban' || !target)
    return null;

  return {
    userId: target.userId,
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
