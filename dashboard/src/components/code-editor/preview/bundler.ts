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

// The widget bundled in the browser with esbuild-wasm over an in-memory file system (server preview.js
// vfsPlugin and buildBundle). `vue` resolves to the overlay runtime's window.Vue, as the server build does
// (EsbuildWidgetBuildService: vue is the one allowed external). `@lib/<slug>` is a library among the files
// (libraryFiles). `@vueuse/core` is the bot's own copy (server VueUseLibrary). Any other package is a build error.
import type {
  Loader,
  Location,
  OnLoadResult,
  OnResolveArgs,
  OnResolveResult,
  Plugin,
} from 'esbuild-wasm/esm/browser.js';
import type { EditorFiles } from '@/composables/useEditorBridge';
import { LIBRARY_PREFIX } from '../library-files';
import { mediaKindOf, mediaLink } from '../media-file';
import { compileVueFile, SfcCompileError } from './sfc-compile';
import { createSourceMap, type SourceMap } from './source-map';
import { loadVueUse, type EsbuildApi, type VueSfcApi } from './toolchain';

export type PreviewLabel =
  | 'previewCannotResolve' |
  'previewMissingFile' |
  'previewMediaMissing' |
  'previewVueCompile' |
  'previewMountError' |
  'previewOwnFilesOnly' |
  'previewUnsupportedImport';

export type Translate = (key: PreviewLabel, values: Record<string, string>) => string;

export type Bundle = {
  javascript: string;
  css: string;
  bundleMap: SourceMap | null;
  vueMaps: ReadonlyMap<string, SourceMap>;
};

type BundleInput = {
  esbuild: EsbuildApi;
  sfc: VueSfcApi | null;
  files: EditorFiles;
  entry: string;
  translate: Translate;
  // A module script of a plain HTML page. It has no Vue runtime.
  html?: boolean;
};

// A Vue entry exports a component and mounts nothing, so the bundle starts from a root that mounts it.
const VUE_ENTRY = '__nnz_vue_main__.js';
const VUE_NAMESPACE = 'nnzvue';
const VFS_NAMESPACE = 'nnzvfs';
const VUEUSE = '@vueuse/core';
const VUEUSE_SHARED = '@vueuse/shared';
const VUEUSE_NAMESPACE = 'nnzvueuse';
const ANY = /.*/;

const LOADER_BY_EXTENSION = {
  ts: 'ts',
  tsx: 'tsx',
  jsx: 'jsx',
  json: 'json',
  css: 'css',
} as const satisfies Record<string, Loader>;

const RESOLVE_SUFFIXES = [
  '',
  '.js',
  '.ts',
  '.jsx',
  '.tsx',
  '.mjs',
  '.vue',
  '.json',
  '/index.js',
  '/index.ts',
  '/index.jsx',
  '/index.tsx',
  '/index.vue',
] as const;

function isLoaderExtension(extension: string): extension is keyof typeof LOADER_BY_EXTENSION {
  return Object.hasOwn(LOADER_BY_EXTENSION, extension);
}

function loaderOf(path: string): Loader {
  const extension = path.slice(path.lastIndexOf('.') + 1).toLowerCase();

  return isLoaderExtension(extension)
    ? LOADER_BY_EXTENSION[extension]
    : 'js';
}

function resolveRelative(files: EditorFiles, importer: string, specifier: string): string | null {
  const slash = importer.lastIndexOf('/');
  const segments = slash === -1
    ? []
    : importer.slice(0, slash).split('/');

  for (const segment of specifier.split('/')) {
    if (segment === '.' || segment === '') continue;

    if (segment === '..') {
      segments.pop();
    } else {
      segments.push(segment);
    }
  }

  const base = segments.join('/');

  const candidates = RESOLVE_SUFFIXES.map((suffix) => base + suffix);

  return candidates.find((candidate) => candidate in files) ?? null;
}

// A position esbuild can show: the file and the author's own line.
function lineLocation(source: string, file: string, line: number): Partial<Location> {
  return {
    file,
    line,
    column: 0,
    lineText: source.split('\n')[line - 1] ?? '',
  };
}

// The first line of `file` that mentions `needle`: where an import of it was written.
function locateText(
  files: EditorFiles,
  file: string,
  needle: string,
): Partial<Location> | undefined {
  const source = files[file] ?? '';
  const index = source.split('\n').findIndex((text) => text.includes(needle));

  return index === -1
    ? undefined
    : lineLocation(source, file, index + 1);
}

function vueEntrySource(entry: string, translate: Translate): string {
  const mountError = JSON.stringify(translate('previewMountError', { message: '{message}' }));

  // Vue hands render and setup errors to this handler instead of logging them, so it reports them.
  return `import __App from "./${entry}";\n` +
    'import { createApp } from "vue";\n' +
    'try { window.__nnzApp = createApp(__App); window.__nnzApp.config.errorHandler = function (e) { window.NomNomz.reportError(e); }; window.__nnzApp.mount("#app"); }\n' +
    `catch (e) { window.NomNomz.reportError(e); var d = document.getElementById("app"); if (d) { d.textContent = ${mountError}.replace("{message}", (e && e.message) || e); } }`;
}

// Only VueUse itself imports its shared half.
function isVueUse(path: string, importerNamespace: string): boolean {
  return path === VUEUSE || (path === VUEUSE_SHARED && importerNamespace === VUEUSE_NAMESPACE);
}

function resolveImport(
  input: BundleInput,
  { path, importer, namespace }: OnResolveArgs,
): OnResolveResult {
  if (path === 'vue' && !input.html)
    return { path, namespace: VUE_NAMESPACE };

  // Without side effects esbuild leaves out every function the widget does not use.
  if (isVueUse(path, namespace) && !input.html) {
    return {
      path,
      namespace: VUEUSE_NAMESPACE,
      sideEffects: false,
    };
  }

  const library = `${path}/index.ts`;

  if (path.startsWith(LIBRARY_PREFIX) && library in input.files)
    return { path: library, namespace: VFS_NAMESPACE };

  if (!path.startsWith('.')) {
    const label = input.html
      ? 'previewOwnFilesOnly'
      : 'previewUnsupportedImport';

    const text = input.translate(label, { path });
    const location = locateText(input.files, importer, path);

    return { errors: [{ text, location }] };
  }

  const resolved = resolveRelative(input.files, importer, path);

  return resolved
    ? { path: resolved, namespace: VFS_NAMESPACE }
    : { errors: [{ text: input.translate('previewCannotResolve', { path, importer }), location: locateText(input.files, importer, path) }] };
}

function loadVue(
  input: BundleInput,
  path: string,
  contents: string,
  maps: Map<string, SourceMap>,
): OnLoadResult {
  if (!input.sfc)
    return { contents, loader: 'js' };

  try {
    return { contents: compileVueFile(input.sfc, path, contents, maps), loader: 'ts' };
  } catch (error) {
    const line = error instanceof SfcCompileError
      ? error.line
      : undefined;
    const message = error instanceof Error
      ? error.message
      : String(error);

    return {
      errors: [{
        text: input.translate('previewVueCompile', { path, message }),
        location: line === undefined
          ? undefined
          : lineLocation(contents, path, line),
      }],
    };
  }
}

function loadFile(input: BundleInput, path: string, maps: Map<string, SourceMap>): OnLoadResult {
  if (path === VUE_ENTRY)
    return { contents: vueEntrySource(input.entry, input.translate), loader: 'js' };

  const contents = input.files[path];

  if (contents === undefined)
    return { errors: [{ text: input.translate('previewMissingFile', { path }) }] };

  if (mediaKindOf(path) !== null) {
    const link = mediaLink(contents);

    return link === null
      ? { errors: [{ text: input.translate('previewMediaMissing', { path }) }] }
      : { contents: `export default ${JSON.stringify(link)};`, loader: 'js' };
  }

  return path.endsWith('.vue')
    ? loadVue(input, path, contents, maps)
    : { contents, loader: loaderOf(path) };
}

function vfsPlugin(input: BundleInput, maps: Map<string, SourceMap>): Plugin {
  return {
    name: 'nnz-vfs',
    setup(build) {
      build.onResolve({ filter: ANY }, (args) =>
        args.kind === 'entry-point'
          ? { path: args.path, namespace: VFS_NAMESPACE }
          : resolveImport(input, args));

      build.onLoad({ filter: ANY, namespace: VUEUSE_NAMESPACE }, async (args) => ({
        contents: await loadVueUse(args.path === VUEUSE
          ? 'core'
          : 'shared'),
        loader: 'js',
      }));

      // The overlay host defines window.Vue before the widget runs (/overlay/vue.js); the import reads it.
      build.onLoad({ filter: ANY, namespace: VUE_NAMESPACE }, () => ({ contents: 'module.exports = window.Vue;', loader: 'js' }));

      build.onLoad({ filter: ANY, namespace: VFS_NAMESPACE }, (args) =>
        loadFile(input, args.path, maps));
    },
  };
}

/** The widget as one ES module with its CSS and source maps. Rejects with esbuild's BuildFailure on an error. */
export async function bundleWidget(input: BundleInput): Promise<Bundle> {
  const vueMaps = new Map<string, SourceMap>();
  const result = await input.esbuild.build({
    entryPoints: [input.sfc
      ? VUE_ENTRY
      : input.entry],
    bundle: true,
    write: false,
    sourcemap: 'external',
    format: 'esm',
    target: input.html
      ? 'esnext'
      : 'es2020',
    outdir: 'nnzout',
    jsx: 'automatic',
    plugins: [vfsPlugin(input, vueMaps)],
    logLevel: 'silent',
  });
  const outputOf = (suffix: string) =>
    result.outputFiles.find((file) => file.path.endsWith(suffix))?.text;
  const mapText = outputOf('.js.map');

  return {
    javascript: outputOf('.js') ?? '',
    css: outputOf('.css') ?? '',
    bundleMap: mapText
      ? createSourceMap(JSON.parse(mapText))
      : null,
    vueMaps,
  };
}
