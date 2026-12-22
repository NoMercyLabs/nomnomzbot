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

import type { ChatLine } from '@/api/chat';
import type { CommandOutcomes } from '@/api/commandOutcomes';

import type { ChatDisplay } from './chatDisplay';

// The two kinds of bot line. The server sets the kind where a reply is made; a line sent on the bot's own
// account, such as a raid call-out or a timer, is need-to-know.
export const botReplyKinds = {
  needToKnow: 'need_to_know',
  fun: 'fun',
} as const;

// Hiding fun replies never hides a need-to-know one: each kind has its own switch. The switches are about
// replies, so a bot line that answers no command always stays.
export function hidesBotReply(line: ChatLine, display: ChatDisplay): boolean {
  if (!line.answersMessageId)
    return false;

  if (line.botReplyKind === botReplyKinds.fun)
    return !display.funReplies;

  if (line.botReplyKind === botReplyKinds.needToKnow)
    return !display.needToKnowReplies;

  return false;
}

// The bot replies that answer one of the given command messages, by the id of the command they answer.
function repliesByCommand(
  lines: readonly ChatLine[],
  commandIds: ReadonlySet<string>,
): Map<string, ChatLine[]> {
  const grouped = new Map<string, ChatLine[]>();

  for (const line of lines) {
    if (!line.answersMessageId || !commandIds.has(line.answersMessageId)) continue;

    const known = grouped.get(line.answersMessageId) ?? [];

    grouped.set(line.answersMessageId, [...known, line]);
  }

  return grouped;
}

// The feed with the command settings applied. A command message becomes a command line holding its outcome
// (the live one wins over the stored one) and, when bundling is on, the bot replies that answer it. With
// command lines off the feed is the feed of today, apart from the hidden bot replies.
export function withCommandLines(
  lines: readonly ChatLine[],
  display: ChatDisplay,
  outcomes: CommandOutcomes,
): ChatLine[] {
  const shown = lines.filter((line) => !hidesBotReply(line, display));

  if (!display.commandLines)
    return shown;

  const commandIds = new Set(shown.filter((line) => line.isCommand).map((line) => line.id));
  const replies = display.bundleReplies
    ? repliesByCommand(shown, commandIds)
    : new Map<string, ChatLine[]>();
  const bundledIds = new Set(
    [...replies.values()].flatMap((group) => group.map((reply) => reply.id)),
  );

  return shown.flatMap((line) => {
    if (bundledIds.has(line.id))
      return [];

    if (!line.isCommand)
      return [line];

    const outcome = outcomes[line.id] ?? line.commandOutcome ?? null;

    return [{ ...line, command: { outcome, replies: replies.get(line.id) ?? [] } }];
  });
}
