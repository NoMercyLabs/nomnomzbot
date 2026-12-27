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

// Every plain sign-in lands here. It shows the platform buttons and the refusals of the login page, so it loads
// those words too.
export const welcomeRoute = {
  path: 'welcome',
  name: 'welcome',
  meta: { requiresAuth: true, open: true },
  component: () =>
    loadPage(
      () => import('./WelcomeView.vue'),
      (locale) => import(`./i18n/${locale}.json`),
      (locale) => import(`../login/i18n/${locale}.json`),
    ),
} as const satisfies RouteRecordRaw;
