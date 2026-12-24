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

import { lookup, oneOf } from '@/lib/array';
import { clockTime } from '@/lib/time';
import { actionTitle } from '@/views/dashboard/pipelines/components/stepWords';

import type { ActionRequiredItem } from './actionRequired';
import { attentionRoute } from './actionRequiredRoute';

// The server sends an attention item as words KEYS plus named parameters, never prose. This file
// turns one into the title, the message and the page to open. It is the Vue twin of the app's
// AttentionText.kt. It sits beside the API type because it reads that type and nothing else.

export interface AttentionWords {
  title: string;
  message: string | null;
  open: string | null;
  route: string | null;
}

export interface AttentionTranslator {
  t: (key: string, named?: Record<string, string | number>) => string;
  te: (key: string) => boolean;
  locale: { readonly value: string };
}

const WORDS = 'frame.inbox.attention.';

// These titles come in a one and a many form, picked by the item count.
const COUNTED_TITLES = [
  'attention_held_title',
  'attention_unmanaged_rewards_title',
  'attention_song_lost_title',
] as const satisfies readonly string[];

const PROVIDER_NAMES = {
  spotify: 'Spotify',
  youtube: 'YouTube',
  discord: 'Discord',
  kick: 'Kick',
  kick_bot: 'Kick',
} as const satisfies Record<string, string>;

const SOURCE_NAMES = {
  unban_requests: 'attention_source_name_unban_requests',
} as const satisfies Record<string, string>;

function providerName(provider: string): string {
  return lookup(PROVIDER_NAMES, provider) ?? provider.charAt(0).toUpperCase() + provider.slice(1);
}

function titleKeyOf(item: ActionRequiredItem): string {
  const counted = oneOf(COUNTED_TITLES, item.titleKey);

  if (counted === undefined) {
    return item.titleKey;
  }

  return Number(item.count) > 1
    ? `${counted}_many`
    : `${counted}_one`;
}

function messageKeyOf(item: ActionRequiredItem): string {
  const noDetail =
    item.messageKey === 'attention_shared_ban_twitch_ban_failed_message' &&
    !item.parameters.detail?.trim();

  return noDetail
    ? 'attention_shared_ban_twitch_ban_failed_no_detail_message'
    : item.messageKey;
}

// The server names features by key; the reader gets the words the grant dialog uses for them.
function featureWords(features: string, i18n: AttentionTranslator): string {
  const words = features.split(',').map((feature) => {
    const path = `common.regrantDialog.features.${feature}`;

    if (!i18n.te(path)) {
      return i18n.t(`${WORDS}attention_permissions_other`);
    }

    const sentence = i18n.t(path);

    return sentence.charAt(0).toLocaleLowerCase(i18n.locale.value) + sentence.slice(1);
  });

  return [...new Set(words)].join('; ');
}

// The share of a budget that covers everything is the word "all" on the wire.
function shareWords(share: string, i18n: AttentionTranslator): string {
  return share === 'all'
    ? i18n.t(`${WORDS}attention_tts_budget_share_all`)
    : share;
}

function titleNamed(
  item: ActionRequiredItem,
  i18n: AttentionTranslator,
  now: Date,
) {
  const { provider = '', source = '', until, action = '' } = item.parameters;
  const sourceKey = lookup(SOURCE_NAMES, source) ?? 'attention_source_name_unknown';

  return {
    ...item.parameters,
    count: Number(item.count),
    provider: providerName(provider),
    until: clockTime(until, now, i18n.locale.value),
    source: i18n.t(WORDS + sourceKey),
    action: actionTitle(action, i18n),
  } as const satisfies Record<string, string | number>;
}

function messageNamed(
  item: ActionRequiredItem,
  i18n: AttentionTranslator,
) {
  const { category = '', features = '', share = '' } = item.parameters;

  return {
    ...item.parameters,
    count: Number(item.count),
    category: category.trim() || i18n.t(`${WORDS}attention_held_category_unknown`),
    features: featureWords(features, i18n),
    share: shareWords(share, i18n),
  } as const satisfies Record<string, string | number>;
}

// A failed action that happened more than once is one notice, so its title says how often.
function repeatMark(item: ActionRequiredItem): string {
  const count = Number(item.count);

  return item.kind === 'owner_action_failed' && count > 1
    ? ` (${count}×)`
    : '';
}

export function attentionWords(
  item: ActionRequiredItem,
  i18n: AttentionTranslator,
  now: Date = new Date(),
) {
  const titlePath = WORDS + titleKeyOf(item);
  const messagePath = WORDS + messageKeyOf(item);
  const title = i18n.te(titlePath)
    ? i18n.t(titlePath, titleNamed(item, i18n, now))
    : i18n.t(`${WORDS}attention_unknown_title`);
  const message = i18n.te(messagePath)
    ? i18n.t(messagePath, messageNamed(item, i18n))
    : null;

  // A notice can name its own Open button, such as "Open OBS"; the others use the shared word.
  const openPath = `${WORDS}${item.titleKey.replace(/_title$/, '_open')}`;

  return {
    title: title + repeatMark(item),
    message,
    open: i18n.te(openPath)
      ? i18n.t(openPath)
      : null,
    route: attentionRoute(item.deepLinkRoute),
  } as const satisfies AttentionWords;
}
