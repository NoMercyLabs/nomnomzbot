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

// The editor reads VueUse's types from npm, and the bot builds widgets with its own copy of the code. After an
// update of @vueuse/core, copy the two files again (server Content/Widgets/Vendor/README.md).
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, it } from 'vitest';
import { withoutBrowserSpeech } from '../monaco/vueuse-speech';

const PACKAGE = resolve(process.cwd(), 'node_modules/@vueuse/core');
const VENDOR = resolve(process.cwd(), '../server/src/NomNomzBot.Infrastructure/Content/Widgets/Vendor');

it.each([
  ['vueuse-core.js', 'dist/index.js'],
  ['vueuse-shared.js', 'node_modules/@vueuse/shared/dist/index.js'],
])('%s is the same VueUse as the editor\'s types', (copy, original) => {
  const source = readFileSync(resolve(PACKAGE, original), 'utf8');
  const isSame = readFileSync(resolve(VENDOR, copy), 'utf8') === withoutBrowserSpeech(source);

  expect(isSame).toBe(true);
});

it('the editor\'s types leave out browser speech and keep the rest', () => {
  const source = readFileSync(resolve(PACKAGE, 'dist/index.d.ts'), 'utf8');
  const types = withoutBrowserSpeech(source);

  expect(types).not.toMatch(/useSpeechS/i);
  expect(types).toContain('declare function useSpeechRecognition');
  expect(types).toContain('declare function useStepper');
});
