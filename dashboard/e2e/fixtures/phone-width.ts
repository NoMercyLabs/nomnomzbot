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
import { adminPageKeys } from '@/views/dashboard/admin/adminKeys';
import { featurePages } from '@/views/site/features/components/featurePages';
import { extraReplies, startFakeApi } from '@/views/site/home/preview/fakeApi';
import statusCapture from '@/views/site/home/preview/fixtures/integrations-status.json';
import { createPreviewApp } from '@/views/site/home/preview/previewApp';
import { channelPath, get } from '@/views/site/home/preview/replies/shape';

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

// The sample channel has linked everything. With ?connections=mixed it looks like a channel in real life: Kick was
// never connected, the Spotify sign-in stopped working, and Discord and YouTube run.
function mixConnections(): void {
  const running = ['twitch', 'youtube', 'discord'];

  const data = statusCapture.data.map((status) => ({
    ...status,
    connected: running.includes(status.provider),
    accountName: running.includes(status.provider)
      ? 'A channel with a rather long name'
      : null,
    needsReauth: status.provider === 'spotify',
  }));

  extraReplies.push(get(`${channelPath}/integrations/status`, {
    status: 'ok',
    data,
    args: [],
  }));
}

// With ?person=admin the sample person runs the platform, so the admin pages open. They have no sample data: a page
// shows its frame and its empty or failed state.
function signInAsAdmin(): void {
  extraReplies.push(get('/api/v1/auth/me', {
    status: 'ok',
    data: {
      id: 'sample-owner',
      username: 'crumb_tv',
      displayName: 'crumb_tv',
      profileImageUrl: null,
      color: null,
      broadcasterType: 'affiliate',
      isAdmin: true,
      createdAt: '2025-01-01T00:00:00Z',
      platformPermissions: Object.values(adminPageKeys),
    },
    args: [],
  }));
}

const asked = new URLSearchParams(location.search);

if (asked.get('connections') === 'mixed') {
  mixConnections();
}

if (asked.get('person') === 'admin') {
  signInAsAdmin();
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
