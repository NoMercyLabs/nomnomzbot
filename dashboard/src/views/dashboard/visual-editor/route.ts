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

// The canvas takes the whole width, so the visual editor is its own page under Overlays.
export const dashboardVisualEditorRoute = {
  path: 'overlays/visual-editor',
  name: 'dashboard-visual-editor',
  meta: {
    action: 'widget:read',
    flag: 'visual-editor',
  },
  component: () =>
    loadPage(
      () => import('./VisualEditorView.vue'),
      (locale) => import(`./i18n/${locale}.json`),
    ),
} as const satisfies RouteRecordRaw;
