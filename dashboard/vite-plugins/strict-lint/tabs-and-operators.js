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

import { withFix } from './with-fix.js';

const TAB_AS_SPACES = '  ';
const TEXT_NODES = new Set(['Literal', 'TemplateElement']);

// The no-tabs rule with a fix, in the script, the template and the style of a file. A tab inside a text of the
// script is part of what that text says, so it stays.
export function replaceTabs(rule) {
  return withFix(rule, ({ loc }, source) => {
    const start = source.getIndexFromLoc(loc.start);
    const length = loc.end.column - loc.start.column;

    if (TEXT_NODES.has(source.getNodeByRangeIndex(start)?.type)) return [];

    return [{ range: [start, start + length], text: TAB_AS_SPACES.repeat(length) }];
  });
}

function hasParentheses(node, source) {
  return source.getTokenBefore(node)?.value === '(' && source.getTokenAfter(node)?.value === ')';
}

// Of the two mixed operators, the one that is worked out first: the one with the warning, or the side of it that
// faces the other.
function innerOf(node, { leftOperator, rightOperator }, source) {
  const isLeft = node.operator === leftOperator;
  const side = isLeft
    ? node.right
    : node.left;
  const other = isLeft
    ? rightOperator
    : leftOperator;

  return side.operator === other && !hasParentheses(side, source)
    ? side
    : node;
}

// The no-mixed-operators rule with a fix: parentheses around the part that already ran first.
export function addParentheses(rule) {
  return withFix(rule, ({ node, data }, source) => {
    const [start, end] = innerOf(node, data, source).range;

    return [{ range: [start, start], text: '(' }, { range: [end, end], text: ')' }];
  });
}
