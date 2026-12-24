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

import { describe, expect, it } from 'vitest';

import router from '@/router';

import { isNamed, missingWords, pageRoutes } from './routeWords';

const routes = pageRoutes();

// A page opened first has only its own words files, the shared ones, and what its parts load with ensureWords.
// A key outside those shows as raw text, for example "dashboard.stream.info.categorySearch".
describe('the words of each page', () => {
  it('reads every named page of the router', () => {
    const unread = router
      .getRoutes()
      .filter((route) => route.name !== undefined && route.meta.comingSoon === undefined)
      .map((route) => String(route.name).replace(/^u:/, ''))
      .filter((name) => !routes.some((route) => isNamed(route, name)));

    expect(unread).toEqual([]);
  });

  // It reads the source of every page, which takes about ten seconds on a fast computer.
  it('loads each key a page can show, in English and Dutch', { timeout: 120_000 }, () => {
    const broken = routes
      .map((route) => ({ name: route.name, missing: missingWords(route) }))
      .filter((route) => route.missing.length > 0);
    const lines = broken.flatMap((route) =>
      route.missing.map((word) => `${route.name} [${word.locale}] ${word.key} (${word.file})`));

    expect(lines, `${broken.length} of ${routes.length} routes`).toEqual([]);
  });
});
