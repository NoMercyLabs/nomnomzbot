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

// The browser test pages, built the way the dashboard is released: `E2E_BUILT=1 npx playwright test ...`. The type
// checks of the code editor once crashed in the release only, and tests on the dev server never saw it.
import { readdirSync } from 'node:fs';
import { fileURLToPath, URL } from 'node:url';

import { defineConfig, mergeConfig } from 'vite';

import dashboard from './vite.config';

const fixtures = fileURLToPath(new URL('./e2e/fixtures/', import.meta.url));

// Named entries, like the app's own (vite.config.ts): the two input objects merge; a list would not.
const pages = Object.fromEntries(readdirSync(fixtures)
  .filter((name) => name.endsWith('.html'))
  .map((name) => [`fixture-${name.slice(0, -5)}`, `${fixtures}${name}`]));

export default mergeConfig(dashboard, defineConfig({
  build: { outDir: 'dist-e2e', rollupOptions: { input: pages } },
}));
