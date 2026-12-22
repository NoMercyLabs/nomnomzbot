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

import { createRequire } from 'node:module';
import { dirname, join } from 'node:path';

import strict from '@nomercy-entertainment/strict-typescript';
import type { Linter } from 'eslint';
import { rolldown, type Plugin as RolldownPlugin } from 'rolldown';
import type { Plugin } from 'vite';

const MODULE = 'virtual:strict-lint';
const BLOCKS = 'strict-lint:blocks';
const EMPTY = 'strict-lint:empty';

const require = createRequire(import.meta.url);
// The folder name, not a URL: a unit test that loads a build config gives this module no file URL.
const folder = join(import.meta.dirname, 'strict-lint');
const eslintRoot = dirname(require.resolve('eslint/package.json'));

const NODE_PARTS = join(folder, 'node-parts.cjs');
const ESLINT_PARTS = join(folder, 'eslint-parts.cjs');

const STAND_INS = new Map<string, string>([
  ['eslint', ESLINT_PARTS],
  ['eslint/use-at-your-own-risk', ESLINT_PARTS],
  ['eslint:rules', join(eslintRoot, 'lib/rules/index.js')],
  ['eslint:source-code', join(eslintRoot, 'lib/languages/js/source-code/index.js')],
  // The npm versions for browsers; the slash keeps Node's own module of that name out.
  ['events', require.resolve('events/')],
  ['path', require.resolve('path-browserify')],
]);

const NODE_MODULES = new Set([
  'assert',
  'crypto',
  'fs',
  'fs/promises',
  'inspector',
  'module',
  'os',
  'perf_hooks',
  'process',
  'source-map-support',
  'tty',
  'url',
  'util',
]);

function standInFor(source: string): string | undefined {
  const name = source.replace(/^node:/, '');

  return STAND_INS.get(name) ?? (NODE_MODULES.has(name)
    ? NODE_PARTS
    : undefined);
}

// A Windows build names the importer with backslashes.
const VUE_PLUGIN = /[\\/]eslint-plugin-vue[\\/]/;

// The rule list already holds what these presets say, and they look up files on a disk while they load.
function isVuePreset(source: string, importer = ''): boolean {
  return source.startsWith('./configs/') && VUE_PLUGIN.test(importer);
}

type Parser ={ meta?: { name?: string } };

// A parser is code; its name finds it again in the browser.
function withoutCode(block: Linter.Config): object {
  const { plugins, languageOptions, ...rest } = block;

  return {
    ...rest,
    ...plugins && { plugins: Object.keys(plugins) },
    ...languageOptions && { languageOptions },
  };
}

function parserName(key: string, value: Parser | string): Parser | string | undefined {
  return key === 'parser' && typeof value === 'object'
    ? value.meta?.name
    : value;
}

/** The published strict rules as JSON. They are read from the package on every build, so no rule is copied here. */
function ruleBlocks(): string {
  const config = strict({
    vue: true,
    typeChecked: false,
    vitest: false,
    playwright: false,
    oxlint: false,
  });

  return JSON.stringify(config.map(withoutCode), parserName);
}

function browserParts(): RolldownPlugin {
  return {
    name: 'nnz:strict-lint-parts',
    resolveId(source, importer) {
      if (source === BLOCKS) return BLOCKS;

      return isVuePreset(source, importer)
        ? EMPTY
        : standInFor(source);
    },
    load(id) {
      if (id === EMPTY) return 'export {};';

      return id === BLOCKS
        ? `export default ${ruleBlocks()};`
        : undefined;
    },
  };
}

async function bundleRules(): Promise<string> {
  const bundle = await rolldown({
    input: join(folder, 'strict-lint.js'),
    platform: 'browser',
    // ESLint loads esquery with require(), which needs its main file and not its module one.
    resolve: { mainFields: ['browser', 'main', 'module'] },
    plugins: [browserParts()],
    // The packages' own notes on eval and circular imports; a missing module still throws.
    logLevel: 'silent',
  });

  try {
    const { output } = await bundle.generate({ format: 'esm', minify: true, codeSplitting: false });

    return output[0].code;
  }
  finally {
    await bundle.close();
  }
}

let rules: Promise<string> | undefined;

// `virtual:strict-lint`: ESLint with the published strict rules, as one module that runs in a browser worker.
// A test imports strict-lint/strict-lint.js itself, which then only needs the rule list.
export function strictLint(): Plugin {
  return {
    name: 'nnz:strict-lint',
    resolveId(source) {
      return source === MODULE || source === BLOCKS
        ? `\0${source}`
        : undefined;
    },
    async load(id) {
      if (id === `\0${BLOCKS}`) return `export default ${ruleBlocks()};`;

      if (id !== `\0${MODULE}`) return undefined;

      rules ??= bundleRules();

      return { code: await rules, map: null, moduleSideEffects: true };
    },
  };
}
