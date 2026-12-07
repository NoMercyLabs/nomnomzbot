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

export type ScriptInputs = { variables: string[]; usesArgs: boolean };

const VARIABLE_READ = /bot\.getVar\(\s*(['"])([^'"]+)\1/g;
const ARGS_READ = /\bbot\.args\b/;

// What a script reads from whatever starts it, taken from its own code: the pipeline variables it asks
// for by name, and whether it uses the words typed after a command. The bot declares no events for a script.
export function readInputs(source: string): ScriptInputs {
  const names = Array.from(source.matchAll(VARIABLE_READ), (match) =>
    match[2] ?? '');

  return {
    variables: [...new Set(names)],
    usesArgs: ARGS_READ.test(source),
  };
}
