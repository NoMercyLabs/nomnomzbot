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

import type { Component } from 'vue';
import Crown from '~icons/nnz/crown';
import Diamond from '~icons/nnz/diamond';

import type { CommunityMember } from '@/api/community';
import type { PersonProfile } from '@/api/people';
import { trustTiers, type TrustTier } from '@/api/vocabulary';
import { lookup } from '@/lib/array';
import { personOn, type PersonRef } from '@/lib/person';

export type RoleKey = 'broadcaster' | 'moderator' | 'vip' | 'subscriber' | 'artist';

// Twitch's own badge per role in its own color (owner 2026-10-14). A subscriber and a moderator carry
// the platform logo instead: both roles belong to one platform.
export const roleIcons = {
  broadcaster: { icon: Crown, color: 'text-role-broadcaster' },
  vip: { icon: Diamond, color: 'text-role-vip' },
  moderator: { icon: Diamond, color: 'text-role-moderator' },
  subscriber: { icon: Diamond, color: 'text-role-subscriber' },
  artist: { icon: Diamond, color: 'text-role-artist' },
} as const satisfies Record<RoleKey, {
  icon: Component;
  color: `text-role-${RoleKey}`;
}>;

// Twitch sends a subscription tier as its code ("1000"); a person reads it as its number.
const tierNumbers = {
  1000: 1,
  2000: 2,
  3000: 3,
} as const satisfies Record<string, number>;

// The tier number for a Twitch tier code, or null for a code Twitch has not defined.
export function tierNumber(code: string | number | null | undefined): number | null {
  const digits = Number(code);

  return lookup(tierNumbers, String(digits)) ?? null;
}

export type ChannelAccount = {
  login?: string | null;
  provider?: string | null;
};

// The broadcaster is the channel's own account; a stored role row never makes someone else the broadcaster.
// A login is unique on one platform only, so a Kick person with the login of a Twitch channel is not its owner.
export function isChannelOwner(person: CommunityMember, channel: ChannelAccount | null): boolean {
  return (
    sameLogin(person.username, channel?.login) &&
    channelReaches(channel?.provider, personOn(person.platform, person.id))
  );
}

// The roles the bot can prove for a person: the channel's own account, Twitch's own answers (isVip,
// isModerator), the channel role the bot stores, and the subscription the bot has seen. A role it cannot
// prove is left out.
export function roleKeys(
  person: CommunityMember,
  profile: PersonProfile | null,
  channel: ChannelAccount | null,
): RoleKey[] {
  const stored = profile?.identity.managementRole?.toLowerCase();
  const roles: RoleKey[] = [];

  if (isChannelOwner(person, channel)) {
    roles.push('broadcaster');
  }

  if (stored === 'moderator' || person.isModerator === true) {
    roles.push('moderator');
  }

  if (stored === 'artist' || person.isArtist === true) {
    roles.push('artist');
  }

  if (person.isVip === true) {
    roles.push('vip');
  }

  if (profile?.activity?.isSubscriber === true || Boolean(profile?.identity.subTier)) {
    roles.push('subscriber');
  }

  return roles;
}

export type SanctionTarget = { username: string; roles: readonly RoleKey[] };

function sameLogin(a: string | null | undefined, b: string | null | undefined): boolean {
  return Boolean(a) && Boolean(b) && a?.toLowerCase() === b?.toLowerCase();
}

// A ban, unban or timeout runs on the channel's own platform, so it reaches only the people there. A channel
// whose platform is not known reaches nobody.
export function channelReaches(
  channelPlatform: string | null | undefined,
  person: PersonRef,
): boolean {
  return person.platform === channelPlatform;
}

// VIP, moderator, shoutout, warn and the suspicious flag exist on Twitch only.
export function twitchChannelReaches(
  channelPlatform: string | null | undefined,
  person: PersonRef,
): boolean {
  return channelPlatform === 'twitch' && channelReaches(channelPlatform, person);
}

// Whether the signed-in person can time out or ban this target. Twitch refuses it on yourself and on the
// broadcaster, and only the broadcaster can sanction a moderator (a lead moderator too). Delete stays open.
export function canSanction(
  me: string | null | undefined,
  channelLogin: string | null | undefined,
  target: SanctionTarget,
): boolean {
  if (sameLogin(me, target.username) || sameLogin(channelLogin, target.username))
    return false;

  if (target.roles.includes('broadcaster'))
    return false;

  return !target.roles.includes('moderator') || sameLogin(me, channelLogin);
}

export type TwitchStanding = 'affiliate' | 'partner';

const standings = ['affiliate', 'partner'] as const satisfies TwitchStanding[];

// The person's Twitch channel status. Twitch sends "" for a channel with neither, and that is no status.
export function twitchStanding(profile: PersonProfile | null): TwitchStanding | null {
  return standings.find((standing) =>
    standing === profile?.identity.broadcasterType) ?? null;
}

// A channel the bot has read from Twitch (it knows the account age) that is no affiliate or partner has no Twitch emotes.
export function hasNoTwitchEmotes(profile: PersonProfile | null): boolean {
  return profile?.identity.accountCreatedAtUtc != null && twitchStanding(profile) === null;
}

// The tier the bot resolved for this person, or null when it could not say or sent a name we do not know.
export function trustTier(profile: PersonProfile | null): TrustTier | null {
  return trustTiers.find((tier) =>
    tier === profile?.identity.trustTier) ?? null;
}

// Only the bot's Regular tier earns the Regular mark.
export function isRegular(profile: PersonProfile | null): boolean {
  return trustTier(profile) === 'Regular';
}
