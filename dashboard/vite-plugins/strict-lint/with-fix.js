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

// Gives a rule that only warns an automatic fix: `editsOf` answers what to write where for one warning.
export function withFix(rule, editsOf) {
  return {
    ...rule,
    meta: { ...rule.meta, fixable: 'code' },
    create(context) {
      const report = (problem) => context.report({
        ...problem,
        fix: (fixer) => editsOf(problem, context.sourceCode)
          .map(({ range, text }) => fixer.replaceTextRange(range, text)),
      });

      return rule.create(Object.create(context, { report: { value: report } }));
    },
  };
}
