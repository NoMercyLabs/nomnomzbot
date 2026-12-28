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

import type { DiscordChannel } from '@/api/discord';

import en from '../i18n/en.json';
import nl from '../i18n/nl.json';
import { defaultChannelFor } from '../ruleDefaults';

function channel(name: string, canPost = true, type = 0): DiscordChannel {
  return {
    id: name,
    name,
    type,
    parentId: null,
    position: 0,
    canPost,
    unavailableReasonCode: null,
    unavailableReason: null,
  };
}

// A Super Chat reaches the cheer alert too, and its number is money in cents, not a count of Bits.
describe('the cheer message a new Discord rule starts with', () => {
  it.each([
    ['en', en],
    ['nl', nl],
  ])('%s prints the amount in the words of its platform, never the bare count', (_locale, words) => {
    const text = words.dashboard.discord.defaults.cheer;

    expect(text).not.toContain('bits');
    expect(text).toContain('amount');
    expect(text).toContain('user');
    expect(text).toContain('message');
  });
});

describe('the channel a new Discord rule starts with', () => {
  it('picks the live-streams channel for go-live', () => {
    const channels = [channel('general'), channel('live-streams'), channel('memes')];

    expect(defaultChannelFor('go_live', channels)).toBe('live-streams');
  });

  it('prefers a channel the bot can post in over a better named one it cannot', () => {
    const channels = [channel('live-streams', false), channel('announcements')];

    expect(defaultChannelFor('go_live', channels)).toBe('announcements');
  });

  it('takes the better named channel when the bot can post in none, since it raises its own access', () => {
    const channels = [channel('memes', false), channel('live-streams', false)];

    expect(defaultChannelFor('go_live', channels)).toBe('live-streams');
  });

  it('picks an alerts channel for a follow and falls back to general', () => {
    expect(defaultChannelFor('new_clip', [channel('general'), channel('alerts')])).toBe(
      'alerts',
    );

    expect(defaultChannelFor('new_clip', [channel('support'), channel('general')])).toBe(
      'general',
    );
  });

  it('skips voice channels and categories', () => {
    const channels = [channel('Voice', true, 2), channel('Info', true, 4), channel('chat')];

    expect(defaultChannelFor('schedule', channels)).toBe('chat');
  });

  it('answers nothing when there is no text channel at all', () => {
    expect(defaultChannelFor('go_live', [channel('Voice', true, 2)])).toBe('');
  });
});
