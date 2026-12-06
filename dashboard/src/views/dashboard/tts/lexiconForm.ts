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

import { ApiError } from '@/api/errors';
import type { TtsLexiconDraft, TtsLexiconEntry } from '@/api/ttsRules';

export const matchKinds = ['word', 'exact'] as const;

const duplicateStatus = 409;

export type LexiconSort = 'name' | 'replacement';

export type LexiconForm = {
  phrase: string;
  replacement: string;
  ipa: string;
  matchKind: string;
};

export function lexiconForm(entry: TtsLexiconEntry | null) {
  return {
    phrase: entry?.phrase ?? '',
    replacement: entry?.replacement ?? '',
    ipa: entry?.ipa ?? '',
    matchKind: entry?.matchKind ?? 'word',
  } as const satisfies LexiconForm;
}

export function lexiconDraft(form: LexiconForm) {
  return {
    phrase: form.phrase.trim(),
    replacement: form.replacement.trim(),
    matchKind: form.matchKind,
    ipa: form.ipa.trim() || null,
  } as const satisfies TtsLexiconDraft;
}

export function isComplete(form: LexiconForm): boolean {
  return form.phrase.trim() !== '' && form.replacement.trim() !== '';
}

// The bot refuses a second rule with the same phrase and match.
export function isDuplicate(error: Error): boolean {
  return error instanceof ApiError && error.status === duplicateStatus;
}
