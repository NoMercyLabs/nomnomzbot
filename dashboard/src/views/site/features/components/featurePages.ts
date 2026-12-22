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

import { followEventType } from '@/views/site/home/preview/replies/eventResponses';
import { pipelineIdOf, stepIdOf } from '@/views/site/home/preview/replies/pipelines';
import { quoteIdOf } from '@/views/site/home/preview/replies/quotes';
import { featherRewardId } from '@/views/site/home/preview/replies/rewards';
import { timerIdOf } from '@/views/site/home/preview/replies/timers';
import { voiceTriggerIdOf } from '@/views/site/home/preview/replies/voiceTriggers';
import { widgetIdOf } from '@/views/site/home/preview/replies/widgets';

// The real dashboard page that shows each feature at work (Stoney, 2026-12-22: "It should actually show the full
// feature at work"). The capture script opens each path on the sample channel and photographs the page; the
// features page shows that picture (`/showcase/features/<key>.webp`).
export const featurePages = {
  overlays: `/app/overlays?id=${widgetIdOf('Now Playing')}`,
  obs: '/app/obs',
  streamInfo: '/app/stream',
  platforms: '/app/settings/integrations',
  livePage: '/app',
  vtube: '/app/vtube-studio',
  builtins: '/app/commands?view=builtin&builtin=followage',
  commands: '/app/commands?command=socials',
  eventReplies: `/app/event-responses?event=${followEventType}`,
  timers: `/app/triggers-timers?timer=${timerIdOf(0)}`,
  quotes: `/app/quotes?quote=${quoteIdOf(5)}`,
  polls: '/app/polls',
  voiceTriggers: `/app/voice-triggers?voice=${voiceTriggerIdOf(0)}`,
  spam: '/app/settings/spam-defense',
  steps: '/app/settings/escalation',
  trust: '/app/settings/trust-policy',
  queue: '/app/settings/unban-requests',
  history: '/app/events',
  roles: '/app/settings/permissions?view=actions&area=moderation',
  rewards: `/app/channel-points?reward=${featherRewardId}`,
  games: '/app/games',
  giveaways: '/app/giveaways?giveaway=sample-giveaway-0',
  leaderboards: '/app/economy?view=leaderboards&leaderboard=sample-board-0',
  currency: '/app/economy',
  store: '/app/economy?view=catalog&catalog=sample-item-0',
  songRequests: '/app/music',
  tts: '/app/tts',
  sounds: '/app/sounds?sound=sample-sound-0',
  voices: '/app/tts?view=voices',
  mediaShare: '/app/media-share',
  // The gallery is the "New overlay" dialog of the overlays page; the capture script opens it.
  gallery: '/app/overlays',
  visualEditor: '/app/overlays/visual-editor',
  pipelines: `/app/pipelines/${pipelineIdOf('Raid response')}?step=${stepIdOf('Raid response', 'play_tts')}`,
  scripts: '/app/scripts?script=sample-script-1',
  streamStats: '/app/analytics',
  chatStats: '/app/analytics?view=chat',
  recap: '/app/analytics?view=recaps',
  discord: '/app/settings/discord',
  spotify: '/app/settings/integrations',
  streamDeck: '/app/settings/api-devices',
  supporters: '/app/supporters',
  chatConsole: '/app/chat',
  people: '/app/people?u=daisy_plays',
  permits: '/app/people?u=toast_goblin&tab=data',
  automod: '/app/settings/automod',
  blockedTerms: '/app/settings/blocked-terms',
  chatFilters: '/app/settings/chat-filters',
  banned: '/app/settings/banned',
  reports: '/app/settings/reports',
  shoutouts: '/app/settings/shoutouts',
  adScheduler: '/app/settings/ad-scheduler',
  greetings: '/app/settings/engagement-triggers',
  personality: '/app/settings/bot-personality',
  basics: '/app/settings/bot-basics',
  ownBot: '/app/settings/white-label-bot',
  guestStar: '/app/settings/guest-star',
  webhooks: '/app/settings/webhooks',
  customFeeds: '/app/settings/custom-event-feeds',
  pickLists: '/app/pick-lists?list=sample-picklist-0',
  federation: '/app/settings/federation',
  yourData: '/app/settings/your-data',
  eventJournal: '/app/settings/event-journal',
  channelManagement: '/app/settings/channel-management',
  featureSwitches: '/app/settings/features',
  resourceLimits: '/app/settings/resource-limits',
  lurk: '/app/commands?view=builtin&builtin=lurk',
  whitelist: '/app/commands?view=builtin&builtin=whitelist',
  massBan: '/app/commands?view=builtin&builtin=allow',
} as const;

export type FeatureKey = keyof typeof featurePages;
