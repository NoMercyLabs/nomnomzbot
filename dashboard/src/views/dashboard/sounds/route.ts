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

export const dashboardSoundsRoute = {
  path: 'sounds',
  name: 'dashboard-sounds',
  meta: { action: 'sounds:read' },
  component: () =>
    loadPage(
      () => import('./SoundsView.vue'),
      (locale) => import(`./i18n/${locale}.json`),
      // The names of the roles live with the permissions page; the clip editor shows the same words.
      (locale) => import(`../settings/permissions/i18n/${locale}.json`),
    ),
} as const satisfies RouteRecordRaw;
