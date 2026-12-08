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

// The editor carries every feature of the full Monaco editor. A list picked by hand left out Ctrl+Right, Ctrl+/ and
// more. Stoney 2026-12-08: "i asked for full ide behavior dude"
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it } from 'vitest';

const FULL = resolve(process.cwd(), 'node_modules/monaco-editor/esm/vs/editor/editor.main.js');
const OURS = resolve(__dirname, '../monaco/monaco-features.ts');

// Tools for people who work on Monaco itself; the last one swaps the dashboard's colors for Monaco's own.
const NOT_FOR_STREAMERS = new Set<string>([
  'contrib/gpu/browser/gpuActions.js',
  'standalone/browser/inspectTokens/inspectTokens.js',
  'standalone/browser/toggleHighContrast/toggleHighContrast.js',
]);

function importsOf(file: string, pattern: RegExp): string[] {
  return [...readFileSync(file, 'utf8').matchAll(pattern)].map((match) => match[1] ?? '');
}

describe('the features of the code editor', () => {
  it('are all of Monaco\'s', () => {
    const full = importsOf(FULL, /^import '\.\/(.+)';$/gm);
    const ours = new Set(importsOf(OURS, /^import 'monaco-editor\/editor\/(.+)';$/gm));

    expect(full.length).toBeGreaterThan(50);
    expect(full.filter((path) => !ours.has(path) && !NOT_FOR_STREAMERS.has(path))).toEqual([]);
  });
});
