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

import { AST_NODE_TYPES, ESLintUtils, type TSESTree } from '@typescript-eslint/utils';

// The message of an error is raw server English. A view shows errorText or errorToast, which say what went wrong,
// why, and what to do. The places that still print it stand in the baseline with their count, and it only shrinks:
// a file with fewer places than its count fails too, until the count goes down.

const errorName = /error|failure|^cause$/iu;

// The name a value goes by: `loadError`, `queue.error`, `queue.error.value`.
function nameOf(node: TSESTree.Node): string {
  if (node.type === AST_NODE_TYPES.Identifier)
    return node.name;

  if (node.type !== AST_NODE_TYPES.MemberExpression)
    return '';

  if (node.property.type !== AST_NODE_TYPES.Identifier)
    return '';

  return node.property.name === 'value'
    ? nameOf(node.object)
    : node.property.name;
}

function baselineOf(filename: string, baseline: Record<string, number>): number {
  const path = filename.replaceAll('\\', '/');
  const entry = Object.entries(baseline).find(([file]) => path.endsWith(`/${file}`));

  return entry?.[1] ?? 0;
}

export const noRawErrorMessage = ESLintUtils.RuleCreator.withoutDocs({
  meta: {
    type: 'problem',
    schema: [
      {
        type: 'object',
        properties: { baseline: { type: 'object', additionalProperties: { type: 'number' } } },
        required: ['baseline'],
        additionalProperties: false,
      },
    ],
    messages: {
      raw: 'Show errorText(error, t) or errorToast({ what, error }) instead of the raw error message.',
      shrink: 'This file has {{found}} raw error messages left. Lower its count in rawErrorMessages in eslint.config.ts.',
    },
  },
  defaultOptions: [{ baseline: {} as Record<string, number> }],
  create(context, [{ baseline }]) {
    const places: TSESTree.MemberExpression[] = [];
    const allowed = baselineOf(context.filename, baseline);

    return {
      'MemberExpression[property.name=\'message\']'(node: TSESTree.MemberExpression): void {
        if (errorName.test(nameOf(node.object))) {
          places.push(node);
        }
      },
      'Program:exit'(program: TSESTree.Program): void {
        for (const node of places.slice(allowed)) {
          context.report({ node, messageId: 'raw' });
        }

        if (places.length < allowed) {
          context.report({
            node: program,
            messageId: 'shrink',
            data: { found: places.length },
          });
        }
      },
    };
  },
});
