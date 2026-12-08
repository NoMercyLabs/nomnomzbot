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

// The names Bunny Fonts and Fontsource give their files: open-sans-latin-700-italic.woff2.
const LETTERS = [
  'arabic', 'bengali', 'chinese-[a-z]+', 'cyrillic', 'devanagari', 'greek', 'gujarati', 'gurmukhi', 'hebrew',
  'japanese', 'kannada', 'khmer', 'korean', 'latin', 'malayalam', 'sinhala', 'tamil', 'telugu', 'thai', 'vietnamese',
].join('|');

const BUNNY = new RegExp(`^(.+?)-(?:${LETTERS})(?:-ext)?-(?:\\d{3}|wght)-(?:normal|italic)$`, 'i');
const VARIABLE = /^(.+?)(?:-Italic)?-VariableFont_.*$/i;
const CUT = /^(.+)[-_](?:(?:thin|extralight|light|regular|medium|semibold|bold|extrabold|black)(?:italic)?|italic)$/i;

/** The font-family name of a project's font file. The overlay page gives it the same name (server project-files.js). */
export function fontFamilyOf(path: string): string {
  const name = path.replace(/^.*\//, '').replace(/\.[^.]+$/, '');

  return BUNNY.exec(name)?.[1]?.replaceAll('-', ' ') ?? VARIABLE.exec(name)?.[1] ?? CUT.exec(name)?.[1] ?? name;
}
