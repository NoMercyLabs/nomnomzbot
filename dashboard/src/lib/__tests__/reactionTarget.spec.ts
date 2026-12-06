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

import { codeScriptTarget, emptyReaction, randomReplyTarget, scriptIdOf } from '../reactionTarget';

// The bot stores a chosen script as a GUID; the script list names the same script by its ULID. Without the same
// form the picker showed "Pick a script" for a trigger that runs one (Chat triggers, 2026-12-06).
describe('scriptIdOf', () => {
  it('gives a stored GUID in the form the script list uses', () => {
    expect(scriptIdOf(codeScriptTarget('01a178b7-15cd-78bf-917d-387e2f862707'))).toBe('01M5WBE5EDF2ZS2Z9RFRQRC9R7');
  });

  it('leaves an id that is already in that form, and no script, as they are', () => {
    expect(scriptIdOf(codeScriptTarget('01M5WBE5EDF2ZS2Z9RFRQRC9R7'))).toBe('01M5WBE5EDF2ZS2Z9RFRQRC9R7');
    expect(scriptIdOf(null)).toBe('');
  });
});

describe('emptyReaction', () => {
  it('names a random reply with no line, or only blank lines, as missing its replies', () => {
    expect(emptyReaction('full', randomReplyTarget([]))).toBe('common.replyMode.repliesRequired');
    expect(emptyReaction('full', randomReplyTarget(['  ', '']))).toBe('common.replyMode.repliesRequired');
  });

  it('names a code choice with no script as missing its script', () => {
    expect(emptyReaction('full', codeScriptTarget(''))).toBe('common.replyMode.scriptRequired');
  });

  it('lets a filled random reply, a chosen script, a pipeline and a text reply through', () => {
    expect(emptyReaction('full', randomReplyTarget(['Hi']))).toBeNull();
    expect(emptyReaction('full', codeScriptTarget('s1'))).toBeNull();
    expect(emptyReaction('full', { kind: 'pipeline', id: 'p1' })).toBeNull();
    expect(emptyReaction('simple', randomReplyTarget([]))).toBeNull();
  });
});
