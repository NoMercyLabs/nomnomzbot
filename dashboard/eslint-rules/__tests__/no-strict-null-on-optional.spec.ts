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

import { RuleTester } from '@typescript-eslint/rule-tester';
import { afterAll, describe, it } from 'vitest';

import { noStrictNullOnOptional } from '../no-strict-null-on-optional';

RuleTester.afterAll = afterAll;
RuleTester.describe = describe;
RuleTester.it = it;
RuleTester.itOnly = it.only;

const tester = new RuleTester({
  languageOptions: {
    parserOptions: {
      // The app's compiler options: without strict null checks no type holds undefined.
      projectService: {
        allowDefaultProject: ['*.ts'],
        defaultProject: '../../tsconfig.app.json',
      },
      tsconfigRootDir: import.meta.dirname,
    },
  },
});

// A field as the generated contract types it: the server may leave it out.
const song = 'declare const song: { album?: string | null; title: string | null }; ';

tester.run('no-strict-null-on-optional', noStrictNullOnOptional, {
  valid: [
    `${song}song.title === null`,
    `${song}song.album == null`,
    `${song}song.album != null`,
    `${song}song.album === undefined`,
    `${song}(song.album ?? null) === null`,
    `${song}song.album === null || song.album === undefined`,
    `${song}song.album !== null && song.title !== 'a' && song.album !== undefined`,
    `${song}song.album !== undefined && song.album !== null`,
    'declare const loose: any; loose === null',
  ],
  invalid: [
    { code: `${song}song.album === null`, errors: [{ messageId: 'missed' }] },
    { code: `${song}song.album !== null`, errors: [{ messageId: 'missed' }] },
    { code: `${song}null === song.album`, errors: [{ messageId: 'missed' }] },
    {
      code: 'declare const row: { song: string | null } | undefined; row?.song !== null',
      errors: [{ messageId: 'missed' }],
    },
    {
      // Another field's undefined check does not cover this one.
      code: `${song}song.album === null || song.title === undefined`,
      errors: [{ messageId: 'missed' }],
    },
    {
      // Joined the wrong way, the pair covers nothing.
      code: `${song}song.album === null && song.album === undefined`,
      errors: [{ messageId: 'missed' }],
    },
  ],
});
