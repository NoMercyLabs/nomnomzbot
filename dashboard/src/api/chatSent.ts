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

// How a line this browser sent finds the server's copy of it: by the platform's message id from the send
// receipt, else by its sender and exact text. The live feed and a reloaded history use the same match.
import type { ChatLine } from './chat';

// A sent line with no server copy by then is matched by its sender and exact text.
export const confirmWaitMs = 10_000;

// The newest line from about the same moment that is the sender's own and reads exactly the same. The server's
// clock may place it above the early line; an older line with the same words is not it.
function readsTheSame(waiting: ChatLine, line: ChatLine): boolean {
  const from = Date.parse(waiting.timestamp) - confirmWaitMs;

  return !line.sending &&
    line.username.toLowerCase() === waiting.username.toLowerCase() &&
    line.message === waiting.message &&
    Date.parse(line.timestamp) >= from;
}

export function twinOf(lines: readonly ChatLine[], waiting: ChatLine): ChatLine | undefined {
  return [...lines].reverse().find((line) =>
    readsTheSame(waiting, line));
}

// A settled line without a receipt id has only its words to go by; any other waiting line has its id.
function isCopyOf(waiting: ChatLine, line: ChatLine): boolean {
  if (waiting.unconfirmed && waiting.unconfirmed.messageId === null)
    return readsTheSame(waiting, line);

  return (waiting.sending?.messageId ?? waiting.unconfirmed?.messageId) === line.id;
}

export function isAwaitingCopy(line: ChatLine): boolean {
  return Boolean(line.sending ?? line.unconfirmed);
}

// The server's copy of a line this browser sent takes the early line's place and row key; a copy that
// arrived first, before the send call answered, is dropped so the feed keeps one line. Null: no such line.
export function confirmSent(feed: readonly ChatLine[], line: ChatLine): ChatLine[] | null {
  const pending = feed.find((existing) =>
    isAwaitingCopy(existing) && isCopyOf(existing, line));

  if (!pending)
    return null;

  const confirmed: ChatLine = { ...line, localKey: pending.localKey };

  return feed
    .filter((existing) =>
      existing === pending || existing.id !== line.id)
    .map((existing) =>
      existing === pending
        ? confirmed
        : existing);
}
