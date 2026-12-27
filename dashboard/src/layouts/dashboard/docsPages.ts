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

import type { RouteRecordName } from 'vue-router';

import { lookup } from '@/lib/array';
import { pageName } from '@/router/channelRoutes';

const docsSite = 'https://docs.nomnomz.bot';
const adminConsole = 'self-hosting/admin-console';

// Which page of the docs site explains a screen: route name to the file under docs-site/src/content/reference/en.
export const docsPages = {
  'dashboard-home': 'getting-started/dashboard-tour',
  'dashboard-bot-guide': 'getting-started/bot-account',
  'dashboard-people': 'community/people',
  'dashboard-chat': 'community/chat-page',
  'dashboard-viewer-chat': 'community/chat-page',
  'dashboard-stream': 'community/stream-page',
  'dashboard-analytics': 'community/analytics',
  'dashboard-polls': 'economy/polls-and-predictions',
  'dashboard-events': 'community/events',
  'dashboard-obs': 'integrations/obs',
  'dashboard-vtube-studio': 'integrations/vtube-studio',
  'dashboard-music': 'music/song-requests',
  'dashboard-tts': 'audio/text-to-speech',
  'dashboard-media-share': 'audio/media-share',
  'dashboard-sounds': 'audio/sounds',
  'dashboard-commands': 'commands/create-a-command',
  'dashboard-triggers-timers': 'automation/timers-and-chat-triggers',
  'dashboard-voice-triggers': 'audio/voice-triggers',
  'dashboard-pick-lists': 'commands/pick-lists',
  'dashboard-event-responses': 'automation/event-responses',
  'dashboard-pipelines': 'commands/pipelines',
  'dashboard-pipeline': 'commands/pipelines',
  'dashboard-overlays': 'overlays/set-up-overlays',
  'dashboard-visual-editor': 'overlays/set-up-overlays',
  'dashboard-scripts': 'code/scripts',
  'dashboard-channel-points': 'automation/rewards',
  'dashboard-economy': 'economy/currency-and-balances',
  'dashboard-games': 'economy/leaderboards-and-games',
  'dashboard-giveaways': 'economy/giveaways',
  'dashboard-quotes': 'commands/quotes',
  'dashboard-supporters': 'community/supporters',

  'dashboard-settings': 'settings/readability',
  'dashboard-settings-bot-basics': 'settings/bot-basics-and-personality',
  'dashboard-settings-bot-personality': 'settings/bot-basics-and-personality',
  'dashboard-settings-engagement-triggers': 'settings/bot-basics-and-personality',
  'dashboard-settings-shoutouts': 'moderation/shoutouts',
  'dashboard-settings-ad-scheduler': 'settings/ad-scheduler',
  'dashboard-settings-white-label-bot': 'settings/white-label-bot',
  'dashboard-settings-features': 'settings/features',
  'dashboard-settings-integrations': 'integrations/integrations-page',
  'dashboard-settings-discord': 'integrations/discord',
  'dashboard-settings-supporter-sources': 'integrations/supporter-sources',
  'dashboard-settings-federation': 'moderation/linked-channels',
  'dashboard-settings-guest-star': 'community/guest-star',
  'dashboard-settings-api-devices': 'integrations/stream-deck-and-api-devices',
  'dashboard-settings-webhooks': 'integrations/webhooks-and-event-feeds',
  'dashboard-settings-custom-event-feeds': 'integrations/webhooks-and-event-feeds',
  'dashboard-settings-permissions': 'settings/permissions',
  'dashboard-settings-trust-policy': 'moderation/trust-and-escalation',
  'dashboard-settings-escalation': 'moderation/trust-and-escalation',
  'dashboard-settings-event-journal': 'settings/event-journal',
  'dashboard-settings-resource-limits': 'settings/resource-limits',
  'dashboard-settings-billing': 'settings/billing',
  'dashboard-settings-channel-management': 'settings/channel-management',
  'dashboard-settings-your-data': 'settings/your-data-and-privacy',
  'dashboard-settings-spam-defense': 'moderation/spam-defense',
  'dashboard-settings-spam-catches': 'moderation/spam-defense',
  'dashboard-settings-automod': 'moderation/automod-and-chat-filters',
  'dashboard-settings-chat-filters': 'moderation/automod-and-chat-filters',
  'dashboard-settings-blocked-terms': 'moderation/bans-and-blocked-terms',
  'dashboard-settings-banned': 'moderation/bans-and-blocked-terms',
  'dashboard-settings-unban-requests': 'moderation/unban-requests',
  'dashboard-settings-reports': 'moderation/reports',
} as const satisfies Record<string, string>;

// The address the Help link opens. One docs page covers the whole admin console; a screen the docs do not cover
// opens the front page of the docs.
export function docsAddress(routeName: RouteRecordName | null | undefined): string {
  const name = pageName(String(routeName ?? ''));
  const page = name.startsWith('dashboard-admin-')
    ? adminConsole
    : lookup(docsPages, name);

  return page === undefined
    ? docsSite
    : `${docsSite}/reference/${page}`;
}
