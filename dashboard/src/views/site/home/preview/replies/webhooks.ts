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
import { channelPath, get, list, minutesAgo, one } from './shape';

const day = 60 * 24;

// The bot's own outbound webhook event catalog on the server: the label key spells the event type in
// lower snake case, the category key names the group the dashboard lists it under.
const catalogEvents = [
  { eventType: 'ChannelOnlineEvent', category: 'stream' },
  { eventType: 'ChannelOfflineEvent', category: 'stream' },
  { eventType: 'FollowEvent', category: 'followers_subscriptions' },
  { eventType: 'NewSubscriptionEvent', category: 'followers_subscriptions' },
  { eventType: 'GiftSubscriptionEvent', category: 'followers_subscriptions' },
  { eventType: 'CheerEvent', category: 'bits_cheers' },
  { eventType: 'RaidEvent', category: 'raids_shoutouts' },
  { eventType: 'RewardRedeemedEvent', category: 'channel_points' },
  { eventType: 'PollEndedEvent', category: 'polls_predictions' },
] as const;

function labelKeyOf(eventType: string): string {
  const spelled = eventType.replaceAll(/(?<!^)([A-Z])/g, '_$1').toLowerCase();

  return `webhook_event_${spelled}_label`;
}

const catalog = catalogEvents.map((entry) => ({
  eventType: entry.eventType,
  labelKey: labelKeyOf(entry.eventType),
  categoryKey: `webhook_event_category_${entry.category}`,
}));

const outboundHooks = [
  {
    name: 'Stream alerts to the team chat',
    host: 'hooks.example.com',
    path: '/team-chat/live',
    events: ['ChannelOnlineEvent', 'ChannelOfflineEvent'],
    daysAgo: 18,
  },
  {
    name: 'New follower sheet',
    host: 'sheets.example.com',
    path: '/crumb/followers',
    events: ['FollowEvent'],
    daysAgo: 12,
  },
  {
    name: 'Supporter thank-you mailer',
    host: 'mail.example.com',
    path: '/thanks',
    events: ['NewSubscriptionEvent', 'GiftSubscriptionEvent', 'CheerEvent'],
    daysAgo: 9,
  },
  {
    name: 'Raid log',
    host: 'logs.example.com',
    path: '/raids',
    events: ['RaidEvent'],
    daysAgo: 4,
  },
] as const;

const outbound = outboundHooks.map((hook, index) => ({
  id: `sample-outbound-${index}`,
  name: hook.name,
  fqdn: hook.host,
  path: hook.path,
  subscribedEventTypes: hook.events,
  bodyTemplate: null,
  bodyIsJson: true,
  isEnabled: true,
  consecutiveFailureCount: 0,
  disabledAt: null,
  disabledReason: null,
  lastDeliveryAt: minutesAgo(60 * (index + 2)),
  lastSuccessAt: minutesAgo(60 * (index + 2)),
  createdAt: minutesAgo(day * hook.daysAgo),
  updatedAt: minutesAgo(day * hook.daysAgo),
}));

const inboundHooks = [
  {
    name: 'Ko-fi tips',
    adapter: 'Kofi',
    received: 23,
  },
  {
    name: 'Release notes from GitHub',
    adapter: 'Github',
    received: 8,
  },
  {
    name: 'Charity page updates',
    adapter: 'Generic',
    received: 41,
  },
] as const;

const genericConfig = {
  signatureHeaderName: 'X-Signature',
  signaturePrefix: 'sha256=',
  signingStringTemplate: null,
  timestampHeaderName: 'X-Timestamp',
  sharedSecretBodyField: null,
  eventKindJsonPath: '$.type',
  providerEventIdJsonPath: '$.id',
} as const;

const inbound = inboundHooks.map((hook, index) => ({
  id: `sample-inbound-${index}`,
  name: hook.name,
  adapter: hook.adapter,
  ingestUrl: `https://example.com/hooks/in/sample-${index}`,
  verificationSecretSet: true,
  targetPipelineId: null,
  targetEventType: null,
  isEnabled: true,
  lastReceivedAt: minutesAgo(90 * (index + 1)),
  receiveCount: hook.received,
  createdAt: minutesAgo(day * (14 - index * 3)),
  updatedAt: minutesAgo(day * (14 - index * 3)),
  genericConfig: hook.adapter === 'Generic'
    ? genericConfig
    : null,
}));

const hosts = ['hooks.example.com', 'sheets.example.com', 'mail.example.com'] as const;

const allowedHosts = hosts.map((host, index) => ({
  id: `sample-host-${index}`,
  host,
  isEnabled: true,
  approvedByUserId: null,
  createdAt: minutesAgo(day * 20),
  updatedAt: minutesAgo(day * 20),
}));

const deliveries = [
  {
    event: 'ChannelOnlineEvent',
    status: 'Succeeded',
    code: 200,
    ago: 130,
  },
  {
    event: 'ChannelOfflineEvent',
    status: 'Succeeded',
    code: 200,
    ago: 1500,
  },
  {
    event: 'ChannelOnlineEvent',
    status: 'Succeeded',
    code: 204,
    ago: 3000,
  },
].map((delivery, index) => ({
  id: index + 1,
  endpointId: 'sample-outbound-0',
  eventType: delivery.event,
  attempt: 1,
  status: delivery.status,
  responseCode: delivery.code,
  durationMs: 120 + index * 35,
  nextRetryAt: null,
  error: null,
  createdAt: minutesAgo(delivery.ago),
}));

export const webhookReplies: FakeReply[] = [
  get(`${channelPath}/webhooks/outbound`, list(outbound)),
  get(`${channelPath}/webhooks/inbound`, list(inbound)),
  // cspell:disable-next-line -- the route path carries the British spelling
  get(`${channelPath}/webhooks/outbound/event-catalogue`, one(catalog)),
  get(`${channelPath}/webhooks/outbound/*/deliveries`, list(deliveries)),
  get(`${channelPath}/egress-allowlist`, list(allowedHosts)),
];
