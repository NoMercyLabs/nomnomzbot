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

import type { BanInput, ChatLine, TimeoutInput, UnbanInput } from '@/api/chat';

// The slash commands the send box runs through the moderation hooks the dashboard already has. A line that
// starts with "/" is never chat: it runs, or it is refused with a reason, and it never reaches the send call.
export const slashCommands = [
  { name: 'ban', hint: '<user> [reason]' },
  { name: 'unban', hint: '<user>' },
  { name: 'timeout', hint: '<user> [seconds] [reason]' },
  { name: 'delete', hint: '<user>' },
] as const satisfies readonly { name: string; hint: string }[];

export type SlashCommandName = (typeof slashCommands)[number]['name'];

// Twitch commands that exist but have no dashboard hook yet.
const notYetAvailable: ReadonlySet<string> = new Set([
  'untimeout',
  'slow',
  'slowoff',
  'followers',
  'followersoff',
  'subscribers',
  'subscribersoff',
  'emoteonly',
  'emoteonlyoff',
  'uniquechat',
  'uniquechatoff',
  'clear',
  'raid',
  'unraid',
  'shoutout',
  'mod',
  'unmod',
  'vip',
  'unvip',
  'commercial',
  'marker',
  'announce',
  'color',
  'w',
]);

export const defaultTimeoutSeconds = 600;
export const maxTimeoutSeconds = 1_209_600;

export type SlashArgs = {
  target: string;
  seconds: number;
  reason: string | null;
};

// A reason is an i18n key under dashboard.chat.composer.slash.reason, with its values.
export type SlashReason = {
  key: 'notSlash' | 'unknownCommand' | 'unavailable' | 'missingTarget' | 'badSeconds' | 'unknownTarget' | 'failed';
  params: Record<string, string | number>;
};

export type SlashParse =
  | {
    ok: true;
    command: SlashCommandName;
    args: SlashArgs;
  } |
  { ok: false; reason: SlashReason };

// One chatter the commands can name: the target's id, the names it answers to, and its latest message.
export type SlashTarget = {
  userId: string;
  username: string;
  displayName: string;
  lastMessageId: string;
};

// A ban the ban dialog is asked to confirm: from a chat line's menu, or from "/ban" in the send box.
export type BanRequest = {
  userId: string;
  displayName: string;
  reason: string | null;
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

    if (isChat && !byUser.has(line.userId)) {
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

function refuse(key: SlashReason['key'], params: SlashReason['params'] = {}) {
  return { ok: false, reason: { key, params } } as const satisfies SlashParse;
}

function secondsOf(word: string | undefined): number | null {
  if (word === undefined)
    return defaultTimeoutSeconds;

  const seconds = Number(word);

  return Number.isInteger(seconds) && seconds >= 1 && seconds <= maxTimeoutSeconds
    ? seconds
    : null;
}

function isKnown(name: string): name is SlashCommandName {
  return slashCommands.some((command) =>
    command.name === name);
}

// True only for the names this send box owns: the commands it runs and the ones it reports as not yet available.
// Any other "/" text (/me, /shrug) is ordinary chat and goes to the send call as before.
export function isInterceptedSlash(text: string): boolean {
  if (!isSlashLine(text))
    return false;

  const name = (text.slice(1).trim().split(/\s+/u)[0] ?? '').toLowerCase();

  return isKnown(name) || notYetAvailable.has(name);
}

export function parseSlash(text: string) {
  if (!isSlashLine(text))
    return refuse('notSlash');

  const [head = '', ...words] = text.slice(1).trim().split(/\s+/u);
  const name = head.toLowerCase();

  if (notYetAvailable.has(name))
    return refuse('unavailable', { name });

  if (!isKnown(name))
    return refuse('unknownCommand', { name });

  const target = (words[0] ?? '').replace(/^@/u, '');

  if (target === '')
    return refuse('missingTarget', { name });

  const hasSeconds = name === 'timeout';
  const seconds = hasSeconds
    ? secondsOf(words[1])
    : defaultTimeoutSeconds;

  if (seconds === null)
    return refuse('badSeconds', { max: maxTimeoutSeconds });

  const reason = words.slice(hasSeconds && words[1] !== undefined
    ? 2
    : 1).join(' ');

  return {
    ok: true,
    command: name,
    args: {
      target,
      seconds,
      reason: reason === ''
        ? null
        : reason,
    },
  } as const satisfies SlashParse;
}

// The calls a command makes, one per hook; the send box hands in the mutations it holds.
export type SlashActions = {
  ban: (input: BanInput) => Promise<void>;
  unban: (input: UnbanInput) => Promise<void>;
  timeout: (input: TimeoutInput) => Promise<void>;
  remove: (messageId: string) => Promise<void>;
};

export type SlashResult =
  | {
    done: true;
    key: SlashCommandName;
    params: Record<string, string>;
  } |
  { done: false; reason: SlashReason };

export function findTarget(targets: readonly SlashTarget[], name: string): SlashTarget | undefined {
  const wanted = name.toLowerCase();

  return targets.find((target) =>
    target.username.toLowerCase() === wanted || target.displayName.toLowerCase() === wanted);
}

function call(
  command: SlashCommandName,
  args: SlashArgs,
  target: SlashTarget,
  actions: SlashActions,
): Promise<void> {
  switch (command) {
    case 'ban':
      return actions.ban({
        targetUserId: target.userId,
        scope: 'this_channel',
        reason: args.reason,
      });
    case 'unban':
      return actions.unban({ targetUserId: target.userId, scope: 'this_channel' });
    case 'timeout':
      return actions.timeout({
        targetUserId: target.userId,
        durationSeconds: args.seconds,
        reason: args.reason,
      });
    case 'delete':
      return actions.remove(target.lastMessageId);
  }
}

// Runs one slash line. It always answers with a result and never throws, so the caller has no path that sends the
// line as chat.
export async function runSlash(
  text: string,
  targets: readonly SlashTarget[],
  actions: SlashActions,
): Promise<SlashResult> {
  const parsed = parseSlash(text);

  if (!parsed.ok)
    return { done: false, reason: parsed.reason };

  const target = findTarget(targets, parsed.args.target);

  if (!target)
    return { done: false, reason: { key: 'unknownTarget', params: { name: parsed.args.target } } };

  try {
    await call(parsed.command, parsed.args, target, actions);
  } catch {
    return { done: false, reason: { key: 'failed', params: { name: parsed.command } } };
  }

  return {
    done: true,
    key: parsed.command,
    params: { name: target.displayName },
  };
}
