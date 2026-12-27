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

export const stringFolders: Record<'en' | 'nl', string>;
export const editorWords: Record<string, string>;
export function readSchemaKeys(): string[];
export function stringNameOf(schemaKey: string): string;
export function readStrings(folder: string): Map<string, string>;
