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

import type { IDisposable, Uri } from 'monaco-editor/editor/editor.api.js';
import type { InjectionKey } from 'vue';
import type { EditorContext } from './editor-languages';
import { MEDIA_DECLARATIONS } from './media-file';
import { registerVueLanguage, type VirtualFiles } from './monaco/register-vue-language';
import type { SdkText } from './monaco/sdk-texts';

export type LanguageServices = IDisposable & {
  /** The texts in a file that go to the bot; missing on a test page without language services. */
  sdkTexts?: (uri: Uri) => Promise<SdkText[]>;
};

/** Sets up the language services; must register the languages before it first awaits. */
export type LanguageSetup = (
  declarations: VirtualFiles,
  context: EditorContext,
) => Promise<LanguageServices>;

/** Lets a test page swap the setup out, to show the type checks fail without it. */
export const languageSetupKey: InjectionKey<LanguageSetup> = Symbol('code-editor-language-setup');

export const defaultLanguageSetup: LanguageSetup = registerVueLanguage;

const SDK_TYPES_PATH = '/nnz-sdk.d.ts';

const MEDIA_TYPES_PATH = '/nnz-media.d.ts';

// Only a widget can import an image or sound.
export function sdkDeclarations(sdkTypes: string, context: EditorContext): VirtualFiles {
  return {
    ...(sdkTypes
      ? { [SDK_TYPES_PATH]: sdkTypes }
      : {}),
    ...(context === 'widget'
      ? { [MEDIA_TYPES_PATH]: MEDIA_DECLARATIONS }
      : {}),
  };
}

/** A library of the channel as the editor types it: its import name, entry file and published files. */
export type EditorLibrary = {
  slug: string;
  entry: string;
  files: Readonly<Record<string, string>>;
};

function withoutExtension(path: string): string {
  return path.replace(/\.[^./]+$/, '');
}

// The shim the bundler builds too (ScriptLibraryResolver): `@lib/<slug>` is the library's entry file.
function libraryShim(library: EditorLibrary): string {
  const module = `./__lib/${withoutExtension(library.entry)}`;
  const reexport = `export * from '${module}';\n`;

  return /\bexport\s+default\b/.test(library.files[library.entry] ?? '')
    ? `${reexport}export { default } from '${module}';\n`
    : reexport;
}

/**
 * The channel's libraries as virtual files: each under `/node_modules/@lib/<slug>/__lib/`, with an `index.ts`
 * shim beside it, so the TypeScript worker resolves `import ... from '@lib/<slug>'` like any package.
 */
export function libraryDeclarations(libraries: readonly EditorLibrary[]): VirtualFiles {
  const files: Record<string, string> = {};

  for (const library of libraries) {
    const root = `/node_modules/@lib/${library.slug}`;

    for (const [path, text] of Object.entries(library.files)) {
      files[`${root}/__lib/${path}`] = text;
    }

    files[`${root}/index.ts`] = libraryShim(library);
  }

  return files;
}
