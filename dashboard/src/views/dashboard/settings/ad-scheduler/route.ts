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

export const settingsAdSchedulerRoute = {
  path: 'settings/ad-scheduler',
  name: 'dashboard-settings-ad-scheduler',
  meta: {
    navMode: 'settings',
    // The policy can start ads on the channel, so only the broadcaster sees the page.
    action: 'ads:policy:manage',
    titleKey: 'frame.nav.settingsPages.adScheduler',
  },
  component: () =>
    loadPage(
      () => import('./AdSchedulerView.vue'),
      (locale) => import(`./i18n/${locale}.json`),
    ),
} as const satisfies RouteRecordRaw;
