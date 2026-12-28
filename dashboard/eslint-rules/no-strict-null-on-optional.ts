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

import { ESLintUtils, type TSESTree } from '@typescript-eslint/utils';
import ts from 'typescript';

// The server leaves an empty field out of its answer, so a missing value arrives as undefined,
// not null. `field === null` is then right in a test that sends null and wrong on the live bot.

function mayBeUndefined(type: ts.Type): boolean {
  if (type.isUnion())
    return type.types.some(mayBeUndefined);

  return (type.flags & ts.TypeFlags.Undefined) !== 0;
}

function isNull(node: TSESTree.Node): boolean {
  return node.type === 'Literal' && node.raw === 'null';
}

function isUndefined(node: TSESTree.Node): boolean {
  return node.type === 'Identifier' && node.name === 'undefined';
}

// `x === null || x === undefined` and `x !== null && x !== undefined` handle both.
function comparesUndefinedToo(
  node: TSESTree.BinaryExpression,
  subject: string,
  textOf: (part: TSESTree.Node) => string,
): boolean {
  const joiner = node.operator === '==='
    ? '||'
    : '&&';
  let chain: TSESTree.Node = node;

  while (chain.parent?.type === 'LogicalExpression' && chain.parent.operator === joiner) {
    chain = chain.parent;
  }

  const matches = (part: TSESTree.Node): boolean => {
    if (part.type === 'LogicalExpression' && part.operator === joiner)
      return matches(part.left) || matches(part.right);

    if (part.type !== 'BinaryExpression' || part.operator !== node.operator)
      return false;

    return isUndefined(part.right) && textOf(part.left) === subject;
  };

  return matches(chain);
}

export const noStrictNullOnOptional = ESLintUtils.RuleCreator.withoutDocs({
  meta: {
    type: 'problem',
    schema: [],
    messages: {
      missed: '`{{subject}}` may be undefined, and `{{operator}} null` misses that. Use `{{loose}} null`.',
    },
  },
  defaultOptions: [],
  create(context) {
    const services = ESLintUtils.getParserServices(context);
    const textOf = (part: TSESTree.Node): string =>
      context.sourceCode.getText(part);

    return {
      'BinaryExpression[operator=/^[!=]==$/]': (node: TSESTree.BinaryExpression) => {
        if (!isNull(node.left) && !isNull(node.right)) return;

        const other = isNull(node.right)
          ? node.left
          : node.right;

        if (!mayBeUndefined(services.getTypeAtLocation(other))) return;

        const subject = textOf(other);

        if (comparesUndefinedToo(node, subject, textOf)) return;

        context.report({
          node,
          messageId: 'missed',
          data: {
            subject,
            operator: node.operator,
            loose: node.operator.slice(0, 2),
          },
        });
      },
    };
  },
});
