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

// The parts of `eslint` that a plugin may import, without the command line half that needs a disk.
// @typescript-eslint/utils extends each of these classes while it loads.
const { Linter } = require('eslint/universal');
const { SourceCode } = require('eslint:source-code');
const builtinRules = require('eslint:rules');

module.exports = {
  // Read by the typescript-eslint rules that extend one of ESLint's own.
  builtinRules,
  Linter,
  SourceCode,
  ESLint: class {},
  LegacyESLint: class {},
  RuleTester: class {},
};
