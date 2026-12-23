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

import { describe, expect, it } from 'vitest';

import { argumentStepAt, choiceSuggestions, tokenAt, type ChannelCommand } from '../composerSuggest';

import { channelCommands } from './channelCommands';

function stepOf(typed: string) {
  const step = argumentStepAt(channelCommands, typed, typed.length);

  return step && [step.argument.name, step.query, step.start];
}

describe('tokenAt for channel commands', () => {
  it('asks for a command name after an exclamation mark and one letter, first word only', () => {
    expect(tokenAt('!h', 2)).toEqual({
      trigger: '!',
      query: 'h',
      start: 0,
    });

    expect(tokenAt('!', 1)).toBeNull();
    expect(tokenAt('so !h', 5)).toBeNull();
  });
});

describe('argumentStepAt', () => {
  it('names the first argument once a space follows the command, and keeps it while its word is typed', () => {
    expect(stepOf('!hug')).toBeNull();
    expect(stepOf('!hug ')).toEqual(['user', '', 5]);
    expect(stepOf('!hug @bo')).toEqual(['user', '@bo', 5]);
  });

  it('goes on to the next argument after each word, and ends after the last one', () => {
    expect(stepOf('!setpronoun ')).toEqual(['user', '', 12]);
    expect(stepOf('!setpronoun @Alice ')).toEqual(['pronoun', '', 19]);
    expect(stepOf('!setpronoun @Alice they ')).toBeNull();
    expect(stepOf('!ratio @Alice ')).toEqual(['user', '', 14]);
  });

  it('follows the option that was typed to the arguments of that option', () => {
    expect(stepOf('!quote ')).toEqual(['action', '', 7]);
    expect(stepOf('!quote EDIT ')).toEqual(['number', '', 12]);
    expect(stepOf('!quote edit 4 ')).toEqual(['quote', '', 14]);
    expect(stepOf('!quote 4 ')).toBeNull();
  });

  it('finds a command in any letter case, and nothing for one that takes nothing or is not known', () => {
    expect(stepOf('!HUG ')).toEqual(['user', '', 5]);
    expect(stepOf('!ping ')).toBeNull();
    expect(stepOf('!nothere ')).toBeNull();
    expect(stepOf('say !hug ')).toBeNull();
  });
});

describe('choiceSuggestions', () => {
  it('lists the options in their own order, narrowed by the letters typed', () => {
    const hintOf = (taken: ChannelCommand['arguments']): string =>
      taken.map(({ name }) =>
        name).join(' ');

    const options = argumentStepAt(channelCommands, '!quote ', 7)?.argument.options ?? [];
    const rowsFor = (query: string) =>
      choiceSuggestions(options, query, hintOf).map(({ insert, hint }) =>
        [insert, hint]);

    expect(rowsFor('')).toEqual([['add', 'quote'], ['edit', 'number quote'], ['del', 'number']]);
    expect(rowsFor('E')).toEqual([['edit', 'number quote']]);
  });
});
