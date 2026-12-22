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
import { post } from './clickActions';
import { channelPath, get, minutesAgo, one } from './shape';

const day = 60 * 24;

// The bot's own feature catalog (FeatureService.cs): its labels, descriptions and the state a fresh channel
// starts in. The sample channel turned on custom code and link previews on top of the defaults.
const catalog = [
  {
    key: 'custom_code',
    label: 'Custom Code',
    description: 'Author JavaScript scripts to use as pipeline actions for advanced automation.',
    isEnabled: true,
    ageDays: 12,
  },
  {
    key: 'use_7tv',
    label: '7TV Emotes',
    description: 'Render 7TV third-party emotes, including animated ones, in chat.',
    isEnabled: true,
    ageDays: 0,
  },
  {
    key: 'use_bttv',
    label: 'BetterTTV Emotes',
    description: 'Render BetterTTV (BTTV) third-party emotes in chat.',
    isEnabled: true,
    ageDays: 0,
  },
  {
    key: 'use_ffz',
    label: 'FrankerFaceZ Emotes',
    description: 'Render FrankerFaceZ (FFZ) third-party emotes in chat.',
    isEnabled: false,
    ageDays: 0,
  },
  {
    key: 'use_link_preview',
    label: 'Link Previews',
    description: 'Show a preview (title, text, image) for links shared by subscribers.',
    isEnabled: true,
    ageDays: 7,
  },
  {
    key: 'use_chat_html',
    label: 'Chat HTML Fragments',
    description: 'Allow subscribers to post sanitized HTML fragments in chat, shown in the overlay.',
    isEnabled: false,
    ageDays: 0,
  },
  {
    key: 'use_viewer_templates',
    label: 'Viewer Templates',
    description: 'Let viewers with the template permission use text and info helpers in what they type.',
    isEnabled: true,
    ageDays: 0,
  },
] as const;

// The switches a visitor flipped; the bot answers a toggle with the feature as it stands after the flip.
const flipped = new Set<string>();

function isOn(feature: (typeof catalog)[number]): boolean {
  return feature.isEnabled !== flipped.has(feature.key);
}

const rows = () => catalog.map((feature) => ({
  featureKey: feature.key,
  label: feature.label,
  description: feature.description,
  isEnabled: isOn(feature),
  enabledAt: feature.ageDays > 0
    ? minutesAgo(day * feature.ageDays)
    : null,
  requiredScopes: [],
  entitled: true,
  entitlementReason: null,
  requiredTier: null,
}));

// The feature key of …/features/{featureKey}/toggle.
function toggledRow(url: URL): object {
  const featureKey = decodeURIComponent(url.pathname.split('/').at(-2) ?? '');

  const wasFlipped = flipped.delete(featureKey);

  if (!wasFlipped) {
    flipped.add(featureKey);
  }

  return rows().find((row) => row.featureKey === featureKey) ?? {};
}

export const featureSwitchReplies: FakeReply[] = [
  get(`${channelPath}/features`, () =>
    one(rows())),
  post(`${channelPath}/features/*/toggle`, toggledRow),
];
