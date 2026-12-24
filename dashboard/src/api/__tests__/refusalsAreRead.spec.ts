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

import { describe, expect, it } from 'vitest';

const sources = import.meta.glob<string>('../*.ts', {
  query: '?raw',
  import: 'default',
  eager: true,
});

// A call that takes only `data` turns every refusal into "nothing there". In these four, no answer has a meaning
// of its own: not signed in, the sign-in page's own error words, and a bot that is not hosted.
const answersWithoutData = [
  '../auth.ts /api/v{version}/auth/web/exchange',
  '../signIn.ts /api/v{version}/auth/{provider}/device',
  '../signIn.ts /api/v{version}/auth/{provider}/device/poll',
  '../system.ts /api/v{version}/system/status',
] as const satisfies readonly string[];

const dataOnly = /const \{ data(?:: \w+)? \} = await\s+client\.[A-Z]+\(\s*'([^']+)'/gu;

describe('the calls to the bot', () => {
  it('read the refusal, not only the data', () => {
    const found = Object.entries(sources).flatMap(([file, source]) =>
      [...source.matchAll(dataOnly)].map((match) => `${file} ${match[1]}`));

    expect(found).toEqual(answersWithoutData);
  });
});
