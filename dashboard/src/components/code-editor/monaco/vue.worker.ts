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
// Adds `project.typescript` to the type of `setup`.
import type {} from '@volar/typescript';
import { createVueLanguagePlugin, getDefaultCompilerOptions } from '@vue/language-core';
import { createVueLanguageServicePlugins } from '@vue/language-service';
import type { worker } from 'monaco-editor/editor/editor.api.js';
import { start } from 'monaco-editor/editor/editor.worker.start.js';
import ts from 'typescript';
import { create as createTypeScriptSemanticPlugin } from 'volar-service-typescript/lib/plugins/semantic.js';
import { URI } from 'vscode-uri';
import { compilerOptionsFor } from './compiler-options';
import { listOpenFiles } from './import-folders';
import { sdkTextsOf, type SdkTextReader } from './sdk-texts';
import { decodeTemplateTextWithoutPage } from './vue-template-text';
import { vueTypeFiles } from './vue-type-files';
import { createMemoryFileSystem } from './vue-worker-fs';

// The page names the worker after the editor context (register-vue-language.ts).
const context = self.name === 'script'
  ? 'script'
  : 'widget';
const compilerOptions = compilerOptionsFor(context);

// Pug has no web build, and the rest need requests to a TypeScript server plugin that does not run here.
// Emmet needs a Node module; emmet.ts does its work.
const UNSUPPORTED_PLUGINS: ReadonlySet<string> = new Set([
  'emmet',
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

  const service = createTypeScriptWorkerLanguageService({
    typescript: ts,
    compilerOptions,
    workerContext: ctx,
    env: { workspaceFolders: [URI.file('/')], fs },
    uriConverter: { asFileName: uriToFileName, asUri: (fileName) => URI.file(fileName) },
    languagePlugins: [
      createVueLanguagePlugin(ts, compilerOptions, vueCompilerOptions, uriToFileName),
    ],
    languageServicePlugins: [createTypeScriptSemanticPlugin(ts), ...getVueServicePlugins()],
    setup({ project }) {
      if (project.typescript) {
        listOpenFiles(project.typescript.languageServiceHost, context, () =>
          ctx.getMirrorModels().map((model) => model.uri.path));
      }
    },
  });

  return Object.assign(service, {
    getSdkTexts(uri) {
      const model = ctx.getMirrorModels().find((one) => one.uri.toString() === uri);

      return model
        ? sdkTextsOf(model.getValue(), uri.endsWith('.vue'))
        : [];
    },
  } as const satisfies SdkTextReader);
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

decodeTemplateTextWithoutPage();
start((ctx) => lazily(() => createVueLanguageService(ctx)));
