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
import { channelPath, get, list, minutesAgo, sampleChannelId } from './shape';

const connectionId = 'sample-discord-server';
const discord = `${channelPath}/discord`;

// The events the bot posts to Discord for and the placeholders a message may use: the server's own catalog
// (DiscordConfigDefaults.NotificationTriggerCatalog).
const triggers = [
  {
    name: 'go_live',
    placeholders: [
      'broadcaster',
      'channel.name',
      'title',
      'game',
      'channel.platform',
      'channel.url',
      'channel.avatar',
      'stream.thumbnail',
    ],
  },
  { name: 'follow', placeholders: ['user', 'channel.display'] },
  { name: 'subscription', placeholders: ['user', 'tier', 'channel.display'] },
  { name: 'gift_subscription', placeholders: ['user', 'count', 'tier', 'channel.display'] },
  { name: 'cheer', placeholders: ['user', 'amount', 'bits', 'message', 'channel.display'] },
  { name: 'raid', placeholders: ['user', 'viewers', 'channel.display'] },
  { name: 'stream_end', placeholders: ['broadcaster', 'duration', 'channel.name'] },
  {
    name: 'resubscription',
    placeholders: ['user', 'tier', 'months', 'streak', 'message', 'channel.display'],
  },
  {
    name: 'poll_end',
    placeholders: [
      'poll.title',
      'poll.winner',
      'poll.winner.votes',
      'poll.results',
      'channel.display',
    ],
  },
  {
    name: 'prediction_resolved',
    placeholders: [
      'prediction.title',
      'prediction.winner',
      'prediction.winner.points',
      'prediction.winner.users',
      'channel.display',
    ],
  },
] as const;

function trigger(entry: { name: string; placeholders: readonly string[] }) {
  return {
    name: entry.name,
    labelKey: `dashboard.discord.triggers.${entry.name}`,
    placeholders: entry.placeholders,
  } as const satisfies object;
}

const connection = {
  id: connectionId,
  broadcasterId: sampleChannelId,
  guildId: 'sample-guild',
  guildName: 'Crumb Crew',
  botInstalled: true,
  serverConsentStatus: 'approved',
  approvedByDiscordUserId: 'sample-discord-admin',
  approvedAt: minutesAgo(60 * 24 * 14),
  streamerEnabled: true,
  isLinkActive: true,
  createdAt: minutesAgo(60 * 24 * 15),
  updatedAt: minutesAgo(60 * 24 * 2),
  postLiveMembers: true,
} as const;

const goLiveEmbed = {
  title: '{title}',
  description: null,
  color: '#9146FF',
  thumbnailUrl: null,
  imageUrl: '{stream.thumbnail}',
  footerText: null,
  fields: [{
    name: 'Game',
    value: '{game}',
    inline: true,
  }],
  titleUrl: '{channel.url}',
  authorName: '{channel.name} is now live on {channel.platform}!',
  authorIconUrl: '{channel.avatar}',
  authorUrl: null,
  footerIconUrl: null,
  showTimestamp: true,
  buttonLabel: 'Watch Stream',
  buttonUrl: '{channel.url}',
} as const;

type Rule = {
  trigger: string;
  channel: string;
  message: string;
  embed: object | null;
  enabled: boolean;
};

const rules = [
  {
    trigger: 'go_live',
    channel: 'sample-discord-live',
    message:
      '{channel.name} is live on {channel.platform} streaming {game}, {title}. Come hang out: {channel.url}',
    embed: goLiveEmbed,
    enabled: true,
  },
  {
    trigger: 'raid',
    channel: 'sample-discord-chat',
    message: '{user} raided with {viewers} viewers. Say hi!',
    embed: null,
    enabled: true,
  },
  {
    trigger: 'follow',
    channel: 'sample-discord-chat',
    message: 'Welcome {user}, thanks for the follow!',
    embed: null,
    enabled: false,
  },
  {
    trigger: 'stream_end',
    channel: 'sample-discord-live',
    message: 'The stream is over after {duration}. See you next time!',
    embed: null,
    enabled: true,
  },
] as const satisfies readonly Rule[];

function rule(entry: Rule, index: number): object {
  return {
    id: `sample-discord-rule-${index}`,
    guildConnectionId: connectionId,
    triggerType: entry.trigger,
    enabled: entry.enabled,
    targetChannelId: entry.channel,
    pingRoleId: entry.trigger === 'go_live'
      ? 'sample-discord-notify-0'
      : null,
    messageTemplate: entry.message,
    embedConfig: entry.embed,
    milestoneType: null,
    milestoneThreshold: null,
    createdAt: minutesAgo(60 * 24 * 14),
    updatedAt: minutesAgo(60 * 24 * 3),
  };
}

const channels = [
  {
    id: 'sample-discord-live',
    name: 'live-now',
    position: 0,
  },
  {
    id: 'sample-discord-chat',
    name: 'general-chat',
    position: 1,
  },
  {
    id: 'sample-discord-clips',
    name: 'clips-and-art',
    position: 2,
  },
] as const;

function postableChannel(entry: {
  id: string;
  name: string;
  position: number;
}) {
  return {
    id: entry.id,
    name: entry.name,
    type: 0,
    parentId: null,
    position: entry.position,
    canPost: true,
    unavailableReasonCode: null,
    unavailableReason: null,
  } as const satisfies object;
}

const roles = [
  {
    id: 'sample-discord-role-live',
    name: 'Stream pings',
    position: 3,
  },
  {
    id: 'sample-discord-role-crew',
    name: 'Crumb Crew',
    position: 2,
  },
] as const;

function guildRole(entry: {
  id: string;
  name: string;
  position: number;
}) {
  return {
    id: entry.id,
    name: entry.name,
    color: 0xff4f8b,
    position: entry.position,
    managed: false,
    mentionable: true,
    permissions: '0',
  } as const satisfies object;
}

const notifyRoles = [
  {
    id: 'sample-discord-notify-0',
    discordRoleId: 'sample-discord-role-live',
    roleName: 'Stream pings',
    optInCount: 31,
  },
] as const;

function notifyRole(entry: (typeof notifyRoles)[number]) {
  return {
    id: entry.id,
    guildConnectionId: connectionId,
    discordRoleId: entry.discordRoleId,
    roleName: entry.roleName,
    selfAssignEnabled: true,
    dmEnabled: false,
    buttonMessageId: null,
    buttonChannelId: null,
    optInCount: entry.optInCount,
    createdAt: minutesAgo(60 * 24 * 12),
    updatedAt: minutesAgo(60 * 24 * 12),
  } as const satisfies object;
}

const liveRole = {
  id: 'sample-discord-live-role',
  guildConnectionId: connectionId,
  roleId: 'sample-discord-role-crew',
  discordMemberId: 'sample-discord-member',
  enabled: true,
  isCurrentlyApplied: true,
  createdAt: minutesAgo(60 * 24 * 10),
  updatedAt: minutesAgo(60 * 24 * 10),
} as const;

// The posts the bot made for the go-live and raid rules, newest first.
const posts = [
  {
    trigger: 'go_live',
    rule: 0,
    minutesAgo: 140,
  },
  {
    trigger: 'raid',
    rule: 1,
    minutesAgo: 60 * 24 * 2,
  },
  {
    trigger: 'go_live',
    rule: 0,
    minutesAgo: 60 * 24 * 3,
  },
] as const;

function post(entry: (typeof posts)[number], index: number): object {
  return {
    id: `sample-discord-post-${index}`,
    notificationConfigId: `sample-discord-rule-${entry.rule}`,
    triggerType: entry.trigger,
    dedupeKey: `sample-dedupe-${index}`,
    streamId: null,
    postedMessageId: `sample-message-${index}`,
    status: 'sent',
    error: null,
    dispatchedAt: minutesAgo(entry.minutesAgo),
  };
}

const triggerList = triggers.map(trigger);
const ruleList = rules.map(rule);
const channelList = channels.map(postableChannel);
const roleList = roles.map(guildRole);
const notifyRoleList = notifyRoles.map(notifyRole);
const postList = posts.map(post);
const connectionPath = `${discord}/connections/${connectionId}`;

export const discordReplies: FakeReply[] = [
  get(`${discord}/triggers`, list(triggerList)),
  get(`${discord}/connections`, list([connection])),
  get(`${connectionPath}/configs`, list(ruleList)),
  get(`${connectionPath}/guild/channels/postable`, list(channelList)),
  get(`${connectionPath}/guild/roles`, list(roleList)),
  get(`${connectionPath}/roles`, list(notifyRoleList)),
  get(`${connectionPath}/live-role`, list([liveRole])),
  get(`${connectionPath}/dispatch-log`, list(postList)),
  // The page asks the bot to look again whether it is still in the server when it opens.
  {
    method: 'POST',
    path: `${connectionPath}/presence`,
    body: () => ({ status: 'success' }),
  },
];
