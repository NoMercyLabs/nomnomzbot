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

import { createTypeScriptWorkerLanguageService } from '@volar/monaco/worker';
import { createVueLanguagePlugin, getDefaultCompilerOptions } from '@vue/language-core';
import { createVueLanguageServicePlugins } from '@vue/language-service';
import type { worker } from 'monaco-editor/editor/editor.api.js';
import { start } from 'monaco-editor/editor/editor.worker.start.js';
import ts from 'typescript';
import { create as createTypeScriptSemanticPlugin } from 'volar-service-typescript/lib/plugins/semantic.js';
import { URI } from 'vscode-uri';
import { vueTypeFiles } from './vue-type-files';
import { createMemoryFileSystem } from './vue-worker-fs';

const compilerOptions = {
  target: ts.ScriptTarget.ES2022,
  module: ts.ModuleKind.ESNext,
  moduleResolution: ts.ModuleResolutionKind.Bundler,
  lib: ['lib.es2022.d.ts', 'lib.dom.d.ts'],
  strict: true,
  jsx: ts.JsxEmit.Preserve,
  allowNonTsExtensions: true,
} as const satisfies ts.CompilerOptions;

// Pug has no web build, and the rest need requests to a TypeScript server plugin that does not run here.
const UNSUPPORTED_PLUGINS: ReadonlySet<string> = new Set([
  'pug-beautify',
  'vue-template (jade)',
  'vue-extract-file',
  'vue-document-drop',
  'vue-document-highlights',
  'typescript-semantic-tokens',
]);

function uriToFileName(uri: URI): string {
  return uri.path;
}

type ServicePlugins = Parameters<typeof createTypeScriptWorkerLanguageService>[0]['languageServicePlugins'];

// @vue/language-service 3.3.14 ships its own @volar/language-service 2.4.30 next to the
// 2.4.31 of @volar/monaco. The runtime shapes match; only the private class types differ.
function getVueServicePlugins(): ServicePlugins {
  return createVueLanguageServicePlugins(ts).filter(
    (plugin) => !UNSUPPORTED_PLUGINS.has(plugin.name ?? ''),
  ) as ServicePlugins;
}

function createVueLanguageService(ctx: worker.IWorkerContext) {
  const vueCompilerOptions = getDefaultCompilerOptions();
  const fs = createMemoryFileSystem(vueTypeFiles);

  return createTypeScriptWorkerLanguageService({
    typescript: ts,
    compilerOptions,
    workerContext: ctx,
    env: { workspaceFolders: [URI.file('/')], fs },
    uriConverter: { asFileName: uriToFileName, asUri: (fileName) => URI.file(fileName) },
    languagePlugins: [
      createVueLanguagePlugin(ts, compilerOptions, vueCompilerOptions, uriToFileName),
    ],
    languageServicePlugins: [createTypeScriptSemanticPlugin(ts), ...getVueServicePlugins()],
  });
}

// The service reads the mirror models while it is built, but Monaco's worker server only
// exists after this factory returns. So build the service on the first request.
function lazily<T extends object>(create: () => T): T {
  let instance: T | undefined;

  return new Proxy({} as T, {
    get(_target, property) {
      instance ??= create();
      const value = Reflect.get(instance, property) as T[keyof T];

      return typeof value === 'function'
        ? value.bind(instance)
        : value;
    },
  });
}

start((ctx) => lazily(() => createVueLanguageService(ctx)));
