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

import { codeScriptTarget, emptyReaction, randomReplyTarget } from '../reactionTarget';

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
