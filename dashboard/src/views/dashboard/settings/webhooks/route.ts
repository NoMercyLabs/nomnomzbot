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

export const settingsWebhooksRoute = {
  path: 'settings/webhooks',
  name: 'dashboard-settings-webhooks',
  meta: {
    navMode: 'settings',
    action: 'webhooks:outbound:read',
    titleKey: 'frame.nav.settingsPages.webhooks',
  },
  component: () =>
    loadPage(
      () => import('./WebhooksView.vue'),
      (locale) => import(`./i18n/${locale}.json`),
      // Event types read their plain names from the event responses page's words.
      (locale) => import(`../../event-responses/i18n/${locale}.json`),
    ),
} as const satisfies RouteRecordRaw;
