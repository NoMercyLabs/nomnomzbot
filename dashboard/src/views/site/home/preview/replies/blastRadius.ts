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

import type { FakeReply } from '../fakeApi';
import { channelPath, get, one } from './shape';

type Category = {
  categoryKey: string;
  count: number;
  sample: readonly string[];
};

// The answer of "what does deleting or disconnecting this touch": what uses it, in the bot's own category keys.
function radius(categories: readonly Category[]) {
  return one({
    categories,
    isMinimum: false,
    totalReferences: categories.reduce((total, category) => total + category.count, 0),
  });
}

const integrations = `${channelPath}/integrations`;

// A Discord server and the Discord integration are used by the same notification rules and role buttons.
const discordUse = radius([
  {
    categoryKey: 'blast_radius_category_discord_notification_rules',
    count: 2,
    sample: ['Going live', 'New clip'],
  },
  {
    categoryKey: 'blast_radius_category_discord_role_buttons',
    count: 3,
    sample: ['Notify me', 'Clip crew', 'Game nights'],
  },
]);

export const blastRadiusReplies: FakeReply[] = [
  get(
    `${channelPath}/commands/*/blast-radius`,
    radius([
      {
        categoryKey: 'blast_radius_category_pipelines',
        count: 1,
        sample: ['Socials reply'],
      },
      {
        categoryKey: 'blast_radius_category_timers',
        count: 1,
        sample: ['Share the links'],
      },
    ]),
  ),
  get(
    `${channelPath}/rewards/*/blast-radius`,
    radius([
      {
        categoryKey: 'blast_radius_category_redemptions',
        count: 12,
        sample: ['daisy_plays', 'toast_goblin', 'nite_owl22'],
      },
      {
        categoryKey: 'blast_radius_category_event_responses',
        count: 1,
        sample: ['Reward redeemed'],
      },
    ]),
  ),
  get(
    '/api/v1/giveaways/*/blast-radius',
    radius([
      {
        categoryKey: 'blast_radius_category_giveaway_entries',
        count: 34,
        sample: ['daisy_plays', 'pixel_moth', 'moss_wizard'],
      },
      {
        categoryKey: 'blast_radius_category_giveaway_winners',
        count: 1,
        sample: ['tiny_comet'],
      },
    ]),
  ),
  get(
    '/api/v1/sound-clips/*/blast-radius',
    radius([
      {
        categoryKey: 'blast_radius_category_pipeline_steps',
        count: 2,
        sample: ['Raid response', 'Big raid welcome'],
      },
      {
        categoryKey: 'blast_radius_category_commands',
        count: 1,
        sample: ['!airhorn'],
      },
    ]),
  ),
  get(
    `${channelPath}/widgets/*/blast-radius`,
    radius([
      {
        categoryKey: 'blast_radius_category_widget_versions',
        count: 4,
        sample: [],
      },
      {
        categoryKey: 'blast_radius_category_event_responses',
        count: 1,
        sample: ['New follower'],
      },
    ]),
  ),
  get(
    '/api/v1/picklists/*/blast-radius',
    radius([
      {
        categoryKey: 'blast_radius_category_pipeline_steps',
        count: 2,
        sample: ['Random greeting', 'Pick a game'],
      },
    ]),
  ),
  get(`${channelPath}/discord/connections/*/blast-radius`, discordUse),
  get(
    `${integrations}/youtube/blast-radius`,
    radius([
      {
        categoryKey: 'blast_radius_category_reset_chat',
        count: 1,
        sample: [],
      },
      {
        categoryKey: 'blast_radius_category_supporter_connections',
        count: 1,
        sample: ['YouTube members'],
      },
    ]),
  ),
  get(
    `${integrations}/obs/blast-radius`,
    radius([
      {
        categoryKey: 'blast_radius_category_pipeline_steps',
        count: 4,
        sample: ['Switch scene', 'Show source', 'Trigger hotkey'],
      },
    ]),
  ),
  get(`${integrations}/discord/blast-radius`, discordUse),
  get(
    `${integrations}/twitch/blast-radius`,
    radius([
      {
        categoryKey: 'blast_radius_category_reset_chat',
        count: 1,
        sample: [],
      },
      {
        categoryKey: 'blast_radius_category_reset_moderation',
        count: 1,
        sample: [],
      },
    ]),
  ),
  get(
    `${integrations}/spotify/blast-radius`,
    radius([
      {
        categoryKey: 'blast_radius_category_reset_music',
        count: 1,
        sample: [],
      },
    ]),
  ),
];
