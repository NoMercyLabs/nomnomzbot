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

import { existsSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it } from 'vitest';

import { dashboardRoutes } from '@/router/dashboard';

import { docsAddress, docsPages } from '../docsPages';

const docsFolder = resolve(process.cwd(), '../docs-site/src/content/reference/en');
const docsReference = 'https://docs.nomnomz.bot/reference/';
const screens = dashboardRoutes.children.map((route) => String(route.name));

// These screens have no docs page: two are not built yet, and the catalog exists only for developers.
const withoutDocs = ['dashboard-catalog', 'dashboard-gallery', 'dashboard-library'];

describe('the Help link', () => {
  it('leads every screen to a page the docs site has', () => {
    const lost = screens
      .filter((screen) => !withoutDocs.includes(screen))
      .filter((screen) => {
        const address = docsAddress(screen);
        const file = `${address.slice(docsReference.length)}.mdx`;

        return !address.startsWith(docsReference) || !existsSync(resolve(docsFolder, file));
      });

    expect(lost).toEqual([]);
  });

  it('names only screens that exist', () => {
    expect(Object.keys(docsPages).filter((screen) => !screens.includes(screen))).toEqual([]);
  });
});
