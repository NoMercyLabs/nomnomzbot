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

// A command's reply, cut into plain text and the helpers the bot fills in ({user.name}, {count.bonks}).
export type ReplyPart = {
  text: string;
  // The helper's name without its braces; absent on plain text.
  helper?: string;
};

const HELPER = /\{([^{}]+)\}/u;

// Without `fill` a helper keeps its written form; with it, the helper shows what the bot would put there.
export function replyParts(reply: string, fill?: (helper: string) => string): ReplyPart[] {
  return reply.split(new RegExp(HELPER, 'gu')).flatMap((piece, index) => {
    if (index % 2 === 1)
      return [{ text: fill?.(piece) ?? `{${piece}}`, helper: piece }];

    return piece
      ? [{ text: piece }]
      : [];
  });
}
