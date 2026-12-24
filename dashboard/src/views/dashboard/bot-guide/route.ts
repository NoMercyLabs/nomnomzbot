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

import type { RouteRecordRaw } from 'vue-router';

import { loadPage } from '@/i18n';

// The guide draws the sign-in panel of the bot account page, the chat line of the chat page and the step frame of
// the setup wizard, so it loads their words too.
export const dashboardBotGuideRoute = {
  path: 'bot-guide',
  name: 'dashboard-bot-guide',
  meta: { action: 'channelbot:connect', titleKey: 'frame.nav.settingsPages.whiteLabelBot' },
  component: () =>
    loadPage(
      () => import('./BotGuideView.vue'),
      (locale) => import(`./i18n/${locale}.json`),
      (locale) => import(`../settings/white-label-bot/i18n/${locale}.json`),
      (locale) => import(`../chat/i18n/${locale}.json`),
      (locale) => import(`../../site/setup/i18n/${locale}.json`),
    ),
} as const satisfies RouteRecordRaw;
