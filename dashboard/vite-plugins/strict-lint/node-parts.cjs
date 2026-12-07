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

// What the lint packages ask of Node, for a browser. One file stands in for every Node module without an npm
// browser version, so each name below is read by the package named beside it.

// vue-eslint-parser calls it as a function.
function assert(condition, message) {
  if (!condition) throw new Error(message ?? 'Assertion failed');
}

// The packages that plugins load by name while they run.
const BY_NAME = {
  '@eslint-community/eslint-utils': () => require('@eslint-community/eslint-utils'),
  '@typescript-eslint/eslint-plugin': () => require('@typescript-eslint/eslint-plugin'),
  '@typescript-eslint/types': () => require('@typescript-eslint/types'),
  'eslint-scope': () => require('eslint-scope'),
  'espree': () => require('espree'),
};

// eslint-plugin-unused-imports, eslint-plugin-vue, vue-eslint-parser and @stylistic.
function createRequire() {
  return (name) => {
    const load = BY_NAME[name];

    if (!load) throw new Error(`The strict rules do not carry "${name}"`);

    return load();
  };
}

module.exports = Object.assign(assert, { createRequire, env: {} });
