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

import type { CommandArgument, ViewerCommand } from '@/api/viewer';

function argument(kind: string, name = kind, required: boolean | null = null): CommandArgument {
  return {
    kind,
    name,
    required,
    options: [],
  };
}

const quoteAction: CommandArgument = {
  kind: 'choice',
  name: 'action',
  required: false,
  options: [
    { value: 'add', arguments: [argument('text', 'quote', true)] },
    { value: 'edit', arguments: [argument('number', 'number', true), argument('text', 'quote', true)] },
    { value: 'del', arguments: [argument('number', 'number', true)] },
  ],
};

function command(name: string, takes: CommandArgument[], aliases: string[] = []) {
  return {
    name,
    aliases,
    arguments: takes,
  } as const satisfies ViewerCommand;
}

// What the server says the caller may run now, with what each command takes; shaped like the real ones.
export const channelCommands = [
  command('hug', [argument('user')], ['cuddle']),
  command('ping', []),
  command('say', [argument('text')]),
  command('!sr', [argument('text', 'song', true)]),
  command('setpronoun', [argument('user'), argument('text', 'pronoun')]),
  command('ratio', [argument('user'), argument('user')]),
  command('quote', [quoteAction]),
  command('raid', [argument('channel')]),
  // The same word as hug's alias: the list offers it once.
  command('cuddle', []),
];
