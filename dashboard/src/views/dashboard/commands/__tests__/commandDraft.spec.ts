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

import type { CommandListItem } from '@/api/commands';

import { changeOf, draftOf, sameDraft } from '../components/commandDraft';

const row = (overrides: Partial<CommandListItem> = {}): CommandListItem =>
  ({
    name: 'hug',
    tier: 'template',
    templateResponse: '{{user}} hugs {{target}}',
    templateResponses: null,
    minPermissionLevel: 'Everyone',
    cooldownSeconds: 5,
    userCooldownSeconds: 10,
    prefixMode: 'Default',
    matchMode: 'StartsWith',
    ...overrides,
  }) as CommandListItem;

describe('command reply kind', () => {
  it('reads the saved kind into the draft', () => {
    expect(draftOf(row({ replyKind: 'fun' })).botReplyKind).toBe('fun');
  });

  it('counts a command with no kind as need to know', () => {
    expect(draftOf(row()).botReplyKind).toBe('need_to_know');
  });

  it('sends the kind when the streamer changes it, and nothing else', () => {
    const saved = row({ replyKind: 'need_to_know' });
    const draft = { ...draftOf(saved), botReplyKind: 'fun' } as const;

    expect(changeOf(draft, saved)).toEqual({ replyKind: 'fun' });
  });

  it('sends nothing when the kind is unchanged', () => {
    const saved = row({ replyKind: 'fun' });

    expect(changeOf(draftOf(saved), saved)).toEqual({});
  });

  it('sees a changed kind as an edit of the form', () => {
    const saved = row({ replyKind: 'fun' });
    const draft = { ...draftOf(saved), botReplyKind: 'need_to_know' } as const;

    expect(sameDraft(draftOf(saved), draft)).toBe(false);
  });
});
