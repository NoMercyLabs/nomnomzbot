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

import type { ChatLine, ChatLineRedemption } from '@/api/chat';

import type { RedemptionActivityPayload, RewardRedeemedPayload } from './payloads';

export type LineWho = Pick<
  ChatLine,
  'userId' | 'displayName' | 'username' | 'channelId' | 'timestamp' | 'message' | 'color'
>;

// What every line the hub builds from an event has in common: a chat line from a viewer who sent no
// message of their own.
export function eventBaseLine(id: string, who: LineWho): ChatLine {
  return {
    ...who,
    id,
    fragments: [],
    userType: 'viewer',
    isSubscriber: false,
    isVip: false,
    isArtist: false,
    isModerator: false,
    isBroadcaster: false,
    isCheer: false,
    isCommand: false,
    badges: [],
    bitsAmount: 0,
    messageType: 'text',
    provider: 'twitch',
  };
}

function redemptionLine(
  id: string,
  who: LineWho,
  redemption: ChatLineRedemption['redemption'],
): ChatLine {
  return {
    ...eventBaseLine(`redemption:${id}`, who),
    messageType: 'redemption',
    redemption,
  };
}

// A custom channel-point reward. The reward event names no login, so the display name stands in for it.
export function rewardLine(reward: RewardRedeemedPayload): ChatLine {
  return redemptionLine(
    reward.redemptionId,
    {
      userId: reward.userId,
      displayName: reward.userDisplayName,
      username: reward.userDisplayName,
      channelId: reward.broadcasterId,
      timestamp: reward.timestamp,
      message: reward.userInput ?? '',
      color: reward.userColor ?? null,
    },
    {
      kind: 'reward',
      title: reward.rewardTitle,
      cost: reward.cost,
      costUnit: 'channel_points',
    },
  );
}

// An automatic reward or a Power-up.
export function activityLine(activity: RedemptionActivityPayload): ChatLine {
  return redemptionLine(
    activity.redemptionId,
    {
      userId: activity.userId,
      displayName: activity.userDisplayName,
      username: activity.userLogin,
      channelId: activity.broadcasterId,
      timestamp: activity.timestamp,
      message: activity.userInput ?? '',
      color: activity.userColor ?? null,
    },
    {
      kind: activity.kind,
      title: activity.title,
      cost: activity.cost,
      costUnit: activity.costUnit,
    },
  );
}
