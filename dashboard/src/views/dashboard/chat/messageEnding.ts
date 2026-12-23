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

// A message cut before its last three words, which the line keeps together, so a wrapped message never ends
// with one or two words alone. The rest is the space after them: a block drops the space at its own end.
export function splitEnding(text: string) {
  const found = /(?<=\s)(\S+\s+\S+\s+\S+)(\s*)$/u.exec(text);

  return found
    ? {
        start: text.slice(0, found.index),
        ending: found[1],
        rest: found[2],
      }
    : {
        start: text,
        ending: '',
        rest: '',
      };
}
