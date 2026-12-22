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

import { argumentOf, tokenAt } from '../composerSuggest';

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

  it('asks for the first argument once a command and a space are typed', () => {
    expect(tokenAt('!hug ', 5)).toEqual({
      trigger: 'argument',
      query: '',
      start: 5,
      command: 'hug',
    });

    expect(tokenAt('!hug bo', 7)).toEqual({
      trigger: 'argument',
      query: 'bo',
      start: 5,
      command: 'hug',
    });
  });

  it('leaves a word that already has an at sign to the chatter list, and a second argument alone', () => {
    expect(tokenAt('!hug @bo', 8)?.trigger).toBe('@');
    expect(tokenAt('!hug bob ', 9)).toBeNull();
  });
});

describe('argumentOf', () => {
  it('reads a user from a reply that names the argument or the target', () => {
    expect(argumentOf(['{user.name} gives {args} a hug'])).toBe('user');
    expect(argumentOf(['{target} is quiet.'])).toBe('user');
  });

  it('reads other words from an argument variable that is not the whole argument', () => {
    expect(argumentOf(['{args.rest}'])).toBe('text');
  });

  it('takes the user over other words, and none from a reply with no argument variable', () => {
    expect(argumentOf(['{args.rest}', '{args}'])).toBe('user');
    expect(argumentOf(['Pong!', '{user.name} waves'])).toBe('none');
    expect(argumentOf([])).toBe('none');
  });
});
