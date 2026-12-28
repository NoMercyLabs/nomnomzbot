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

// Judges the text that stands under a field (a FieldDescription). A short rule may stand there (WP-UI-56):
// one sentence, short enough to read at a glance, that says more than the label. Anything longer goes
// behind the FieldInfo icon.
import { merge } from '../lib/array';

const longestRule = 80;

export interface FieldHint {
  label: string;
  text: string;
}

function words(text: string): string[] {
  return text.toLowerCase().match(/[\p{L}\p{N}]+/gu) ?? [];
}

export function isShortRule({
  label,
  text,
}: FieldHint): boolean {
  const known = new Set<string>(words(label));
  const oneSentence = !/[.!?]\s+\S/.test(text);
  const saysMore = words(text).some((word) => !known.has(word));

  return text.length <= longestRule && oneSentence && saysMore;
}

const fieldBlock = /<Field(?=[\s>])[^>]*>[\s\S]*?<\/Field>/g;

function keyIn(block: string, tag: string): string | undefined {
  const content = new RegExp(`<${tag}\\b[^>]*>\\s*\\{\\{\\s*\\$?t\\(\\s*['"]([\\w.]+)['"]`);

  return content.exec(block)?.[1];
}

export interface HintKeys {
  label?: string;
  text?: string;
}

// One entry for every FieldDescription of a view. A missing key means the guard cannot read the words: a
// line outside a Field, or one that is not a single translated key.
export function hintKeys(view: string): readonly HintKeys[] {
  const inFields = (view.match(fieldBlock) ?? [])
    .filter((block) => block.includes('<FieldDescription'))
    .map((block) => ({
      label: keyIn(block, 'FieldLabel'),
      text: keyIn(block, 'FieldDescription'),
    }));
  const all = view.match(/<FieldDescription\b/g)?.length ?? 0;
  const outside: HintKeys[] = Array.from({ length: all - inFields.length }, () => ({}));

  return merge(inFields, outside);
}
