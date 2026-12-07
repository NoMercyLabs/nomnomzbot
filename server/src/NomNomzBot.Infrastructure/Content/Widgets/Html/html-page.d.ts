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

/** The source of every module script that uses project files, in page order. */
export function planHtmlPage(files: Readonly<Record<string, string>>, entry: string): string[];

/** The finished page, with the bundled code of each planned script. */
export function renderHtmlPage(
  files: Readonly<Record<string, string>>,
  entry: string,
  bundles: readonly string[],
): string;
