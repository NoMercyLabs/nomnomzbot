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

// Longer endings could be wider than the narrowest feed, so they wrap as they did.
const longestEnding = 24;

// A message cut before its last three words, which the line keeps together, so a wrapped message never ends
// with one or two words alone. A message that is short or ends in long words has no ending to keep.
export function splitEnding(text: string) {
  const ending = /(?<=\s)\S+\s+\S+\s+\S+\s*$/u.exec(text)?.[0] ?? '';

  return ending.length > longestEnding
    ? { start: text, ending: '' }
    : { start: text.slice(0, text.length - ending.length), ending };
}
