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

import { yourDataReplies } from '../replies/yourData';

describe('the sample requests', () => {
  // The bot lists requests newest first and the page shows them as they arrive.
  it('are listed newest first, as the bot lists them', () => {
    const reply = yourDataReplies.find((item) => item.path === '/api/v1/gdpr/requests');
    const { data } = reply?.body(new URL('http://bot.invalid')) as { data: { requestedAt: string }[] };
    const dates = data.map((request) => request.requestedAt);

    expect(dates.length).toBeGreaterThan(1);
    expect(dates).toEqual([...dates].sort().reverse());
  });
});
