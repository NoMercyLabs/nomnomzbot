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

import { readFileSync } from 'node:fs';
import { createMemoryHistory, createRouter } from 'vue-router';
import { describe, expect, it } from 'vitest';

import { dashboardRoutes } from '@/router/dashboard';

import { attentionRoute } from '../actionRequiredRoute';

// The one server file that holds every address an attention item can carry.
const serverRoutes = readFileSync(
  '../server/src/NomNomzBot.Infrastructure/Notifications/DeepLinkRoutes.cs',
  'utf8',
);

const serverAddresses = Array.from(
  serverRoutes.matchAll(/"([a-z][a-z/-]*)(?:\?\w+=[{}\w]+)?"/g),
  (match) => match[1] ?? '',
);

describe('attention route with a query', () => {
  it('keeps the view of the page when the server adds a query', () => {
    expect(attentionRoute('triggers-timers/timers?id=7')).toBe(
      '/app/triggers-timers?view=timers&id=7',
    );
  });

  it('starts a query on a page that has none', () => {
    expect(attentionRoute('overlays?id=7')).toBe('/app/overlays?id=7');
  });
});

describe('attention routes of the server', () => {
  it('finds the addresses in the server file', () => {
    expect(serverAddresses.length).toBeGreaterThan(15);
  });

  it.each(serverAddresses)('has a built dashboard page for the server route %j', (address) => {
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [dashboardRoutes],
    });
    const path = attentionRoute(address) ?? '/missing';

    const page = router.resolve(path).matched.at(-1);

    expect(page?.components).toBeDefined();
    expect(page?.meta.comingSoon).toBeUndefined();
  });
});
