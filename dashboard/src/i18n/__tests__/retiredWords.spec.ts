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

import { join } from 'node:path';

import { describe, expect, it } from 'vitest';

import { merge } from '@/lib/array';

import { findRetiredWords, retiredWords, typedCommandWords } from './retiredWords';
import { codeSentences, jsonTexts, serverCodeTexts, serverStringTexts } from './visibleTexts';

const allWords = merge(retiredWords, typedCommandWords);
const serverSource = join(__dirname, '..', '..', '..', '..', 'server', 'src');

// Every word file in both languages: the shared one, the schema one and each page's own.
const wordFiles: Record<string, unknown> = import.meta.glob(
  [
    '/src/i18n/locales/{en,nl}.json',
    '/src/i18n/schema/{en,nl}.json',
    '/src/views/**/i18n/{en,nl}.json',
  ],
  { eager: true, import: 'default' },
);

function textsNamed(value: string) {
  return [{
    file: 'en.json',
    key: 'page.title',
    value,
  }];
}

describe('retired words', () => {
  it('stay out of the dashboard words, in English and Dutch', () => {
    const texts = Object.entries(wordFiles).flatMap(([file, content]) =>
      jsonTexts(file, content));

    expect(Object.keys(wordFiles)).toEqual(expect.arrayContaining([
      '/src/i18n/locales/en.json',
      '/src/i18n/locales/nl.json',
    ]));

    expect(findRetiredWords(texts, allWords)).toEqual([]);
  });

  it('stay out of the server word files, in English and Dutch', () => {
    const texts = serverStringTexts();
    const folders = new Set(texts.map((text) => text.file));

    expect([...folders]).toEqual([
      'server/i18n/strings/values',
      'server/i18n/strings/values-nl',
    ]);

    expect(findRetiredWords(texts, allWords)).toEqual([]);
  });

  it('stay out of the sentences in the server code', () => {
    const texts = serverCodeTexts(serverSource);

    expect(texts.length).toBeGreaterThan(1000);
    expect(findRetiredWords(texts, retiredWords)).toEqual([]);
  });

  it.each([
    ['Open the pick-list', 'Random response'],
    ['Kies een keuzelijst', 'Random response'],
    ['The top chatters of today', 'Viewer'],
    ['De top-chatter van vandaag', 'Viewer'],
    ['Geef een permit', 'Individual permission'],
    ['Add a new command', 'Create'],
    ['Add, change and delete timers', 'Create, change'],
    ['Een quote toevoegen', 'Maken'],
    ['Toevoegen, wijzigen en verwijderen', 'Maken, wijzigen'],
  ])('"%s" is reported with the words that replace it', (value, replacement) => {
    const problems = findRetiredWords(textsNamed(value), allWords);

    expect(problems).toEqual([expect.stringContaining(`write "${replacement}" instead`)]);
  });

  it.each([
    'A moderator replied !permit to the request',
    'A random viewer: {random.chatter}',
    'Add a source to OBS',
    'Add giveaway codes',
  ])('"%s" is allowed', (value) => {
    expect(findRetiredWords(textsNamed(value), allWords)).toEqual([]);
  });

  it('reads the sentences in C# code, not its comments, log lines or keys', () => {
    const source = [
      '// a "pick list" in a comment',
      '_logger.LogError(ex, "Chatter presence: tick failed.");',
      'Row("random.chatter", "ViewerOne");',
      'return Result.Failure("Pick list not found.");',
    ].join('\n');
    const values = codeSentences('Example.cs', source).map((text) => text.value);

    expect(values).toEqual(['"Pick list not found."']);
  });
});
