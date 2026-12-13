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

import { widgetSampleOf } from '../fire/fire-sample';

const stock = {
  'channel.follow': { user_name: 'TestFollower', reward_id: 'stock' },
  _default: { note: 'fallback' },
};

describe('widgetSampleOf', () => {
  it('sends the widget its own saved sample over the stock one', () => {
    const saved = { 'channel.follow': { user_name: 'Saved' } };

    expect(widgetSampleOf('channel.follow', stock, saved, {})).toEqual({ user_name: 'Saved' });
  });

  it('sends the stock sample with the widget setting ids filled in', () => {
    expect(widgetSampleOf('channel.follow', stock, {}, { rewardId: 'r-42' })).toEqual({
      user_name: 'TestFollower',
      reward_id: 'r-42',
    });
  });

  it('falls back to the default sample for an event without its own', () => {
    expect(widgetSampleOf('channel.raid', stock, {}, {})).toEqual({ note: 'fallback' });
  });
});
