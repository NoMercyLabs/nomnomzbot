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

import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

import {
  editorWords,
  readSchemaKeys,
  readStrings,
  stringFolders,
  stringNameOf,
} from '../../../scripts/lib/serverStrings.mjs';

import type { VisibleText } from './retiredWords';

export function jsonTexts(file: string, node: unknown, path = ''): VisibleText[] {
  if (typeof node === 'string') {
    return [{
      file,
      key: path,
      value: node,
    }];
  }

  if (!node || typeof node !== 'object')
    return [];

  return Object.entries(node).flatMap(([key, value]) => {
    const childPath = path
      ? `${path}.${key}`
      : key;

    return jsonTexts(file, value, childPath);
  });
}

// strings.xml still holds names of the removed app; only names the dashboard can show are read.
export function serverStringTexts(): VisibleText[] {
  const schemaNames = new Set(readSchemaKeys().map(stringNameOf));
  const prefixes = ['template_helper_', ...Object.keys(editorWords)];

  return Object.values(stringFolders).flatMap((folder) =>
    [...readStrings(folder)]
      .filter(([name]) =>
        schemaNames.has(name) || prefixes.some((prefix) => name.startsWith(prefix)))
      .map(([key, value]) => ({
        file: `server/i18n/strings/${folder}`,
        key,
        value,
      })));
}

const logCalls = /\.Log(?:Trace|Debug|Information|Warning|Error|Critical)\([\s\S]*?\);/g;

// Comments are matched too, so a quote inside a comment never opens a string.
const commentsAndLiterals = new RegExp(
  [
    /\/\/[^\n]*/,
    /\/\*[\s\S]*?\*\//,
    /"""[\s\S]*?"""/,
    /@"(?:[^"]|"")*"/,
    /"(?:\\.|[^"\\\n])*"/,
    /'(?:\\.|[^'\\\n])'/,
  ].map((part) => part.source).join('|'),
  'g',
);

// A sentence holds a space; a literal without one is a key or a code.
export function codeSentences(file: string, source: string): VisibleText[] {
  const literals = source.replace(logCalls, '').match(commentsAndLiterals) ?? [];

  return literals
    .filter((literal) => /^@?"/.test(literal) && literal.includes(' '))
    .map((value) => ({
      file,
      key: 'C# text',
      value,
    }));
}

const skippedFolders = /[\\/](?:bin|obj|Migrations)[\\/]/;

export function serverCodeTexts(serverSource: string): VisibleText[] {
  const sentencesOf = (file: string): VisibleText[] => {
    const source = readFileSync(join(serverSource, file), 'utf8');

    return codeSentences(file, source);
  };

  return readdirSync(serverSource, { recursive: true, encoding: 'utf8' })
    .filter((file) => file.endsWith('.cs') && !skippedFolders.test(file))
    .flatMap(sentencesOf);
}
