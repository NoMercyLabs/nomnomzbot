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

// The browser side of the strict rules: ESLint and its plugins, put back into the rule list the build wrote out.
import './browser-process.js';
import { Linter } from 'eslint/universal';
import stylistic from '@stylistic/eslint-plugin';
import typescriptPlugin from '@typescript-eslint/eslint-plugin';
import * as typescriptParser from '@typescript-eslint/parser';
import { plugin as strictPlugin } from '@nomercy-entertainment/strict-typescript/plugin';
import unusedImports from 'eslint-plugin-unused-imports';
import vue from 'eslint-plugin-vue';
import * as vueParser from 'vue-eslint-parser';
import blocks from 'strict-lint:blocks';
import { splitStatements } from './split-statements.js';
import { addParentheses, replaceTabs } from './tabs-and-operators.js';

// Rules that only warn, with the fix they lack.
const WITH_OWN_FIX = {
  'max-statements-per-line': splitStatements(stylistic.rules['max-statements-per-line']),
  'no-mixed-operators': addParentheses(stylistic.rules['no-mixed-operators']),
  'no-tabs': replaceTabs(stylistic.rules['no-tabs']),
};

const PLUGINS = {
  '@stylistic': { ...stylistic, rules: { ...stylistic.rules, ...WITH_OWN_FIX } },
  '@typescript-eslint': typescriptPlugin,
  'strict': strictPlugin,
  'unused-imports': unusedImports,
  vue,
};

const PARSERS = { 'typescript-eslint/parser': typescriptParser, 'vue-eslint-parser': vueParser };

function withParsers(options) {
  const { parser, parserOptions, ...rest } = options;

  return {
    ...rest,
    ...parser && { parser: PARSERS[parser] },
    ...parserOptions && {
      parserOptions: {
        ...parserOptions,
        ...parserOptions.parser && { parser: PARSERS[parserOptions.parser] },
      },
    },
  };
}

function withCode(block) {
  const { plugins, languageOptions, ...rest } = block;

  return {
    ...rest,
    ...plugins && { plugins: Object.fromEntries(plugins.map((name) => [name, PLUGINS[name]])) },
    ...languageOptions && { languageOptions: withParsers(languageOptions) },
  };
}

// The entry file of a widget is always index.vue, so a name of one word is right there.
const WIDGET_FILES = { files: ['**/*.vue'], rules: { 'vue/multi-word-component-names': 'off' } };
const config = [...blocks.map(withCode), WIDGET_FILES];
const linter = new Linter();

// The rules cover .ts and .vue; a .js file is held to the same ones.
function lintName(path) {
  return path.replace(/^\/+/, '').replace(/\.js$/, '.ts');
}

export function lint(code, path) {
  return linter.verify(code, config, { filename: lintName(path) });
}

export function fix(code, path) {
  return linter.verifyAndFix(code, config, { filename: lintName(path) }).output;
}
