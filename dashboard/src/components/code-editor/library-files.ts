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

// The channel's libraries as files, for the type checker and for the widget preview. Both follow the bot's own
// build (ScriptLibraryResolver): the library's files, and a shim that is its entry file.

/** A library of the channel as the editor types it: its import name, entry file and published files. */
export type EditorLibrary = {
  slug: string;
  entry: string;
  files: Readonly<Record<string, string>>;
};

export const LIBRARY_PREFIX = '@lib/';

/** The import name of a library, the same rule as ScriptLibraryResolver.Slug. */
export function librarySlug(name: string): string {
  return name.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '');
}

function withoutExtension(path: string): string {
  return path.replace(/\.[^./]+$/, '');
}

/** A comment or a quoted text, the same rule as ScriptLibraryResolver.NotCode. */
const NOT_CODE = /\/\/[^\n]*|\/\*[\s\S]*?\*\/|<!--[\s\S]*?-->|'(?:\\.|[^'\\\n])*'|"(?:\\.|[^"\\\n])*"/g;

function hasDefaultExport(source: string): boolean {
  return /\bexport\s+default\b/.test(source.replace(NOT_CODE, ' '));
}

function libraryShim(library: EditorLibrary): string {
  const module = `./__lib/${withoutExtension(library.entry)}`;
  const reexport = `export * from '${module}';\n`;

  return hasDefaultExport(library.files[library.entry] ?? '')
    ? `${reexport}export { default } from '${module}';\n`
    : reexport;
}

/** Each library under `<root>@lib/<slug>/__lib/`, with an `index.ts` shim beside it. */
export function libraryFiles(libraries: readonly EditorLibrary[], root = ''): Record<string, string> {
  const files: Record<string, string> = {};

  for (const library of libraries) {
    const folder = `${root}${LIBRARY_PREFIX}${library.slug}`;

    for (const [path, text] of Object.entries(library.files)) {
      files[`${folder}/__lib/${path}`] = text;
    }

    files[`${folder}/index.ts`] = libraryShim(library);
  }

  return files;
}
