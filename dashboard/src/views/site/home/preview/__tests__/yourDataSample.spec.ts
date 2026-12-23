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

type SampleRequest = { requestType: string; requestedAt: string };

function sampleData<Data>(path: string): Data {
  const reply = yourDataReplies.find((item) => item.path === path);

  if (!reply)
    throw new Error(`No sample reply for ${path}`);

  return (reply.body(new URL('http://bot.invalid')) as { data: Data }).data;
}

describe('the sample requests', () => {
  // The bot lists requests newest first and the page shows them as they arrive.
  it('are listed newest first, as the bot lists them', () => {
    const dates = sampleData<SampleRequest[]>('/api/v1/gdpr/requests').map((request) => request.requestedAt);

    expect(dates.length).toBeGreaterThan(1);
    expect(dates).toEqual([...dates].sort().reverse());
  });

  it('hold no finished stop while the sample says use is allowed', () => {
    const state = sampleData<{ thisChannel: boolean; everyChannel: boolean }>('/api/v1/gdpr/opt-out');
    const types = sampleData<SampleRequest[]>('/api/v1/gdpr/requests').map((request) => request.requestType);

    expect(state).toEqual({ thisChannel: false, everyChannel: false });
    expect(types).not.toContain('opt_out');
  });
});
