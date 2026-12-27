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

import { lookup } from '@/lib/array';

// The dashboard address of every page the server names in an attention item (DeepLinkRoutes.cs).
// A route test fails when one of those has no entry here or no page in the router.
const PAGES = {
  home: '/app',
  'api-devices': '/app/settings/api-devices',
  banned: '/app/settings/banned',
  'channel-points': '/app/channel-points',
  'chat/one-channel': '/app/chat',
  discord: '/app/settings/discord',
  economy: '/app/economy',
  'event-responses/responses': '/app/event-responses',
  integrations: '/app/settings/integrations',
  'music/now-playing': '/app/music',
  'music/song-requests': '/app/music',
  obs: '/app/obs',
  overlays: '/app/overlays',
  'people/overview': '/app/people',
  'people/roles': '/app/settings/permissions',
  pipelines: '/app/pipelines',
  reports: '/app/settings/reports',
  scripts: '/app/scripts',
  settings: '/app/settings',
  'triggers-timers/timers': '/app/triggers-timers?view=timers',
  tts: '/app/tts',
  'unban-requests': '/app/settings/unban-requests',
  webhooks: '/app/settings/webhooks',
} as const satisfies Record<string, string>;

// The in-app address for a server route such as "overlays?id=…", or null when there is no such
// page (the Open button then stays hidden). The query picks the one widget or script to open.
export function attentionRoute(serverAddress: string): string | null {
  const [path = '', query] = serverAddress.trim().replace(/^\/+/, '').split('?');
  const page = lookup(PAGES, path.toLowerCase());

  if (page === undefined) {
    return null;
  }

  if (query === undefined) {
    return page;
  }

  // Some pages already carry a query of their own, which picks the view.
  const joiner = page.includes('?')
    ? '&'
    : '?';

  return `${page}${joiner}${query}`;
}
