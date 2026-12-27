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

// The server tells the dashboard what changed, so a query that asks again on a timer needs a reason.
// The allowed ones stand by name in eslint.config.ts; the name is the outermost function or variable around it.

// The place of refetchInterval in channelQuery(channelId, key, fetch, refetchInterval).
const intervalArgument = 3;

function declaredName(node: TSESTree.Node): string | null {
  if (node.type === AST_NODE_TYPES.FunctionDeclaration)
    return node.id?.name ?? null;

  if (node.type === AST_NODE_TYPES.VariableDeclarator && node.id.type === AST_NODE_TYPES.Identifier)
    return node.id.name;

  return null;
}

function outermostName(node: TSESTree.Node): string {
  let name = '';

  for (let at: TSESTree.Node | undefined = node; at; at = at.parent) {
    name = declaredName(at) ?? name;
  }

  return name;
}

export const namedPollers = ESLintUtils.RuleCreator.withoutDocs({
  meta: {
    type: 'problem',
    schema: [
      {
        type: 'object',
        properties: { allow: { type: 'array', items: { type: 'string' } } },
        required: ['allow'],
        additionalProperties: false,
      },
    ],
    messages: {
      poller:
        'Let the server push this change (src/realtime) instead of asking on a timer. When no event exists, add "{{name}}" to the allowed pollers in eslint.config.ts with the reason.',
    },
  },
  defaultOptions: [{ allow: [] as string[] }],
  create(context, [{ allow }]) {
    function check(node: TSESTree.Node): void {
      const name = outermostName(node);

      if (!allow.includes(name)) {
        context.report({
          node,
          messageId: 'poller',
          data: { name },
        });
      }
    }

    return {
      'ObjectExpression > Property[key.name=\'refetchInterval\']': check,
      'CallExpression[callee.name=\'channelQuery\']'(call: TSESTree.CallExpression): void {
        const interval = call.arguments[intervalArgument];

        if (interval) {
          check(interval);
        }
      },
    };
  },
});
