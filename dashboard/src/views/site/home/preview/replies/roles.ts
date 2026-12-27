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
import { channelPath, get, list, minutesAgo } from './shape';

const day = 60 * 24;

// The ladder the bot compares (server ActionDefinitionSeeder): Vip 4, Moderator 10, Broadcaster 40.
const vip = 4;
const moderator = 10;
const broadcaster = 40;

// ManagementRole: Moderator 0, LeadModerator 1, Editor 2, Broadcaster 3. MembershipSource: TwitchBadge 0,
// HelixEditors 1, BotGrant 2, Owner 3.
const team = [
  {
    name: 'crumb_tv',
    role: 3,
    level: broadcaster,
    source: 3,
    owner: true,
    ago: 60 * day,
  },
  {
    name: 'mod_kris',
    role: 0,
    level: moderator,
    source: 0,
    owner: false,
    ago: 45 * day,
  },
  {
    name: 'moss_wizard',
    role: 1,
    level: 20,
    source: 2,
    owner: false,
    ago: 20 * day,
  },
  {
    name: 'byte_baker',
    role: 2,
    level: 30,
    source: 1,
    owner: false,
    ago: 9 * day,
  },
];

const members = team.map((member) => ({
  id: `sample-member-${member.name}`,
  userId: `sample-viewer-${member.name}`,
  username: member.name,
  platform: 'twitch',
  role: member.role,
  levelValue: member.level,
  source: member.source,
  grantedByUserId: null,
  grantedAt: minutesAgo(member.ago),
  lastSyncedAt: minutesAgo(30),
  isOwner: member.owner,
}));

// AuthPlane: Community 0, Management 1. DangerTier: Critical 0, Tos 1, Low 2.
const actions = [
  {
    key: 'moderation:ban',
    default: moderator,
    floor: moderator,
    tier: 2,
    text: 'Ban a viewer',
  },
  {
    key: 'moderation:timeout',
    default: moderator,
    floor: moderator,
    tier: 2,
    text: 'Time out a viewer',
  },
  {
    key: 'moderation:delete_message',
    default: moderator,
    floor: moderator,
    tier: 2,
    text: 'Delete a chat message',
  },
  {
    key: 'moderation:massban',
    default: moderator,
    floor: moderator,
    tier: 0,
    text: 'Ban many accounts at once',
  },
  {
    key: 'commands:read',
    default: moderator,
    floor: vip,
    tier: 2,
    text: 'See custom commands',
  },
  {
    key: 'commands:write',
    default: moderator,
    floor: moderator,
    tier: 2,
    text: 'Create and change custom commands',
  },
  {
    key: 'timers:read',
    default: moderator,
    floor: vip,
    tier: 2,
    text: 'See the timers',
  },
  {
    key: 'timers:write',
    default: moderator,
    floor: moderator,
    tier: 2,
    text: 'Create and change timers',
  },
  {
    key: 'quotes:read',
    default: vip,
    floor: vip,
    tier: 2,
    text: 'See the quotes',
  },
  {
    key: 'quotes:write',
    default: vip,
    floor: vip,
    tier: 2,
    text: 'Add and change quotes',
  },
  {
    key: 'quotes:delete',
    default: moderator,
    floor: moderator,
    tier: 2,
    text: 'Delete a quote',
  },
  {
    key: 'music:queue:moderate',
    default: moderator,
    floor: moderator,
    tier: 2,
    text: 'Skip and remove songs',
  },
  {
    key: 'music:token:read',
    default: broadcaster,
    floor: broadcaster,
    tier: 2,
    text: 'See the music link',
  },
];

// The sample channel let VIPs read its custom commands, and kept the rest as shipped.
const overrides = new Map<string, number>([['commands:read', vip]]);

const matrix = actions.map((action) => {
  const override = overrides.get(action.key);

  return {
    actionDefinitionId: `sample-action-${action.key}`,
    actionKey: action.key,
    plane: 1,
    description: action.text,
    defaultLevel: action.default,
    floorLevel: action.floor,
    floorTier: action.tier,
    isGrantableViaPermit: action.tier !== 0,
    overrideLevel: override ?? null,
    effectiveLevel: override ?? action.default,
  };
});

// PermitGrantType: Role 0, Capability 1.
const permits = [
  {
    name: 'nite_owl22',
    actionKey: 'commands:write',
    ago: 12 * day,
  },
  {
    name: 'daisy_plays',
    actionKey: 'quotes:write',
    ago: 6 * day,
  },
].map((permit) => ({
  id: `sample-permit-${permit.name}`,
  userId: `sample-viewer-${permit.name}`,
  username: permit.name,
  grantType: 1,
  grantedRole: null,
  capabilityActionKey: permit.actionKey,
  grantedByUserId: 'sample-viewer-crumb_tv',
  expiresAt: null,
  revokedAt: null,
  reason: null,
  createdAt: minutesAgo(permit.ago),
}));

export const roleReplies: FakeReply[] = [
  get(`${channelPath}/roles`, list(members)),
  get(`${channelPath}/action-permissions`, list(matrix)),
  get(`${channelPath}/permits`, list(permits)),
];
