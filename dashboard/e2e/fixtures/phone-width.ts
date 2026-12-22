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

// Test page for e2e/phone-width.spec.ts: every dashboard page on the sample channel, the same app the features
// page runs (no sign-in, no bot), so a phone-width test can open each one through the router.
import '@/styles/main.css';
import type { RouteRecordRaw } from 'vue-router';

import { startLocale } from '@/i18n';
import { applyAccent, defaultAccent } from '@/lib/accent';
import { dashboardRoutes } from '@/router/dashboard';
import { featurePages } from '@/views/site/features/components/featurePages';
import { startFakeApi } from '@/views/site/home/preview/fakeApi';
import { createPreviewApp } from '@/views/site/home/preview/previewApp';

declare global {
  interface Window {
    phoneWidth: {
      paths: readonly string[];
      go: (path: string) => Promise<{ route: string; landed: string }>;
    };
  }
}

// A page with an address of its own; a page that needs an id in its address is reached through featurePages.
function staticPaths(routes: readonly RouteRecordRaw[], base: string): string[] {
  return routes.flatMap((route) => {
    const path = route.path === ''
      ? base
      : `${base}/${route.path}`;

    if (path.includes(':'))
      return [];

    const own = route.component === undefined
      ? []
      : [path];

    return own.concat(staticPaths(route.children ?? [], path));
  });
}

applyAccent(defaultAccent);
startFakeApi();
await startLocale();

const preview = createPreviewApp('/app', false);

preview.app.mount('#app');
await preview.router.isReady();

const ownPaths = staticPaths(dashboardRoutes.children, '/app');
const featurePaths: readonly string[] = Object.values(featurePages);
const paths = new Set(ownPaths.concat(featurePaths));

window.phoneWidth = {
  paths: [...paths],
  // Opens a page as a person moves there; answers the route it landed on, which a guard may have changed.
  go: async (path) => {
    await preview.router.push(path);
    const { name, fullPath } = preview.router.currentRoute.value;

    return { route: String(name ?? ''), landed: fullPath };
  },
};

document.body.dataset.ready = 'true';
