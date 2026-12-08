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

/**
 * Each syntax kind: the dashboard token it is painted with, and the TextMate scopes it covers. The first
 * scope is the name the tokenizer gives every token of the kind. A name with no kind is plain code text.
 */
export const SYNTAX_KINDS = [
  { token: '--syntax-comment', scopes: ['comment', 'punctuation.definition.comment'] },
  {
    token: '--syntax-keyword',
    scopes: [
      'keyword',
      'storage',
      'variable.language',
      'keyword.operator.new',
      'keyword.operator.expression',
      'punctuation.definition.template-expression',
    ],
  },
  // Operators are keywords to the grammars; they read as plain code. So does the code in `${}`, which is part of a
  // string to them.
  { token: '--card-foreground', scopes: ['keyword.operator', 'meta.template.expression'] },
  { token: '--syntax-string', scopes: ['string', 'punctuation.definition.string'] },
  { token: '--syntax-number', scopes: ['constant.numeric', 'constant.language', 'constant.character'] },
  {
    token: '--syntax-type',
    scopes: ['entity.name.type', 'support.type', 'support.class', 'entity.other.inherited-class'],
  },
  { token: '--syntax-function', scopes: ['entity.name.function', 'support.function'] },
  { token: '--syntax-tag', scopes: ['entity.name.tag'] },
  { token: '--syntax-attribute', scopes: ['entity.other.attribute-name', 'support.type.property-name'] },
] as const satisfies ReadonlyArray<{ token: `--${string}`; scopes: readonly [string, ...string[]] }>;

export type SyntaxKind = (typeof SYNTAX_KINDS)[number];
