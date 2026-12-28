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

import { actionRequiredKey } from '@/api/actionRequired';
import { channelInfoKey, deletedChannelsKey } from '@/api/channelManagement';
import { chatWebAccessKey } from '@/api/chatWebAccess';
import { myChannelsQuery } from '@/api/channels';
import { builtinsKey, commandsKey } from '@/api/commands';
import { currencyConfigKey, earningRulesKey, savingsJarsKey } from '@/api/economy';
import { discordConnectionsKey } from '@/api/discord';
import { engagementConfigKey } from '@/api/engagement';
import { escalationPolicyKey } from '@/api/escalationPolicy';
import { eventJournalKey } from '@/api/eventJournal';
import { featuresKey } from '@/api/features';
import { gamesKey } from '@/api/games';
import { guestStarKey } from '@/api/guestStar';
import { botStatusKey, connectionsKey, reviewQueueKey } from '@/api/home';
import { integrationsKey, spotifyCredentialsKey } from '@/api/integrations';
import { timersKey } from '@/api/liveOps';
import { massBanListsKey } from '@/api/massBanLists';
import { massBanChannelsKey, massBanOptInKey } from '@/api/massBanOptIn';
import { suspiciousFlagKey } from '@/api/moderation';
import { musicConfigKey, musicQueueKey } from '@/api/music';
import { networkBlockOptInKey } from '@/api/networkBlockOptIn';
import { obsSceneSoundDelaysKey } from '@/api/obsSceneSoundDelays';
import { communityListsKey, viewerProfilesKey } from '@/api/people';
import { actionMatrixKey, membersKey, personGrantsKey } from '@/api/permissions';
import { personalityKey } from '@/api/personalitySettings';
import { pipelinesKey } from '@/api/pipelines';
import { quotesKey } from '@/api/quotes';
import { raidWavesKey } from '@/api/raidWaves';
import { basicsKey } from '@/api/settings';
import { sharedRestrictionsKey } from '@/api/sharedRestrictions';
import { shoutoutSuggestionsKey } from '@/api/shoutouts';
import { autoShoutoutKey } from '@/api/shoutoutSettings';
import { followBotBlocksKey, spamDetectionsKey } from '@/api/spamCatches';
import { spamDefensePolicyKey } from '@/api/spamDefensePolicy';
import { supporterEventsKey } from '@/api/supporters';
import { ttsConfigKey } from '@/api/tts';
import { voiceTriggersKey } from '@/api/voiceTriggers';
import { inboundWebhooksKey, outboundWebhooksKey } from '@/api/webhooks';
import { widgetsKey } from '@/api/widgets';

import type { QueryKeyBuilder } from './hubEvent';

// The key of api/eventResponses.ts. It is built here so this table does not depend on that module.
const eventResponsesKey: QueryKeyBuilder = (channelId) => [
  'channels',
  channelId,
  'event-responses',
];

// The Discord pages key their queries per connection, but the event names no connection, so these
// prefixes mark every connection's rules, notify roles and live role stale.
const discordRulesPrefix: QueryKeyBuilder = (channelId) => ['channels', channelId, 'discord-rules'];
const discordNotifyRolesPrefix: QueryKeyBuilder = (channelId) => [
  'channels',
  channelId,
  'discord-notify-roles',
];
const discordLiveRolePrefix: QueryKeyBuilder = (channelId) => [
  'channels',
  channelId,
  'discord-live-role',
];

// The list of the caller's channels is not per channel, so its key ignores the channel the event names.
const myChannelsKey: QueryKeyBuilder = () => myChannelsQuery.queryKey;

// The domain names are the ones the server services publish with ConfigChanged
// (ActionRequiredChangeNotifier, CommandService, BuiltinCommandService, TtsConfigService, WidgetService, and the
// ChannelConfigChangedEvent publishers). Each domain lists the page queries its change makes stale.
export const configDomainKeys: Record<string, readonly QueryKeyBuilder[]> = {
  // The Twitch web capability health pushes this domain too: a broken capability hides its feature at once.
  notifications: [actionRequiredKey, chatWebAccessKey],
  commands: [commandsKey],
  builtins: [builtinsKey],
  'tts-config': [ttsConfigKey],
  widgets: [widgetsKey],
  timers: [timersKey],
  'voice-triggers': [voiceTriggersKey],
  'event-responses': [eventResponsesKey],
  pipelines: [pipelinesKey],
  'music-config': [musicConfigKey, musicQueueKey],
  'sr-config': [musicConfigKey, musicQueueKey],
  'obs-scene-sound-delays': [obsSceneSoundDelaysKey],
  engagement: [engagementConfigKey],
  'network-blocks': [networkBlockOptInKey],
  'mass-bans': [massBanOptInKey, massBanChannelsKey, massBanListsKey, sharedRestrictionsKey],
  escalation: [escalationPolicyKey],
  'spam-defense': [spamDefensePolicyKey],
  'spam-catches': [spamDetectionsKey, followBotBlocksKey, actionRequiredKey],
  discord: [
    discordConnectionsKey,
    discordRulesPrefix,
    discordNotifyRolesPrefix,
    discordLiveRolePrefix,
  ],
  'channel-settings': [botStatusKey, connectionsKey, integrationsKey, personalityKey, basicsKey],
  features: [botStatusKey, featuresKey],
  webhooks: [connectionsKey, integrationsKey, outboundWebhooksKey, inboundWebhooksKey],
  integrations: [connectionsKey, integrationsKey, spotifyCredentialsKey],
  'moderation-history': [reviewQueueKey, communityListsKey],
  'suspicious-users': [
    reviewQueueKey,
    communityListsKey,
    suspiciousFlagKey,
    sharedRestrictionsKey,
  ],
  'unban-requests': [reviewQueueKey, communityListsKey],
  'viewer-reports': [reviewQueueKey, communityListsKey],
  'raid-assessments': [reviewQueueKey, communityListsKey],
  'raid-waves': [raidWavesKey],
  shoutouts: [viewerProfilesKey, autoShoutoutKey, shoutoutSuggestionsKey],
  'economy-config': [currencyConfigKey],
  'earning-rules': [earningRulesKey],
  'savings-jar': [savingsJarsKey],
  quotes: [quotesKey],
  games: [gamesKey],
  'guest-star': [guestStarKey],
  supporters: [supporterEventsKey],
  permissions: [membersKey, actionMatrixKey, personGrantsKey],
  'event-journal': [eventJournalKey],
  channels: [myChannelsKey, deletedChannelsKey, channelInfoKey, botStatusKey],
};

// A domain with no page key of its own (catalog, picklists, or a
// new one) marks everything the channel owns as stale: every query of a channel starts with one of these three.
export const channelPrefixes = [
  (channelId) => ['channels', channelId],
  (channelId) => ['community', channelId],
  (channelId) => ['dashboard', channelId],
] as const satisfies readonly QueryKeyBuilder[];
