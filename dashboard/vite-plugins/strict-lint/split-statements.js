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

// max-statements-per-line only complains. This gives it a fix: every statement of the block gets its own line, and
// so do the other blocks of the same if/else or try/catch.
const INDENT = '  ';

function statementsOf(holder) {
  const list = holder.type === 'SwitchCase'
    ? holder.consequent
    : holder.body;

  return Array.isArray(list)
    ? list
    : [];
}

function blocksOfIf(statement) {
  let top = statement;

  while (top.parent.type === 'IfStatement' && top.parent.alternate === top) {
    top = top.parent;
  }

  const blocks = [];

  for (let branch = top; branch; branch = branch.alternate) {
    blocks.push(branch.type === 'IfStatement'
      ? branch.consequent
      : branch);
  }

  return blocks;
}

function holdersOf(node) {
  const holder = node.parent;
  const owner = holder.parent;

  if (holder.type !== 'BlockStatement')
    return [holder];

  if (owner.type === 'IfStatement')
    return blocksOfIf(owner);

  const attempt = owner.type === 'CatchClause'
    ? owner.parent
    : owner;

  return attempt.type === 'TryStatement'
    ? [attempt.block, attempt.handler?.body, attempt.finalizer].filter(Boolean)
    : [holder];
}

function breaksOf(holder, source) {
  const statements = statementsOf(holder);

  if (statements.length === 0)
    return [];

  const first = holder.type === 'Program'
    ? statements[0]
    : holder;
  const outer = /^\s*/.exec(source.lines[first.loc.start.line - 1])[0];
  const inner = holder.type === 'Program'
    ? outer
    : outer + INDENT;
  const targets = statements.map((statement) => ({ target: statement, indent: inner }));

  if (holder.type === 'BlockStatement' || holder.type === 'StaticBlock') {
    targets.push({ target: source.getLastToken(holder), indent: outer });
  }

  return targets.flatMap(({ target, indent }) => {
    const before = source.getTokenBefore(target, { includeComments: true });

    return before && before.loc.end.line === target.loc.start.line
      ? [{ range: [before.range[1], target.range[0]], text: `\n${indent}` }]
      : [];
  });
}

export function splitStatements(rule) {
  return withFix(rule, ({ node }, source) =>
    holdersOf(node).flatMap((holder) => breaksOf(holder, source)));
}
