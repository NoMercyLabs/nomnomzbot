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

import { fileURLToPath } from 'node:url';
import { mergeConfig, defineConfig, configDefaults } from 'vitest/config';
import viteConfig from './vite.config.ts';
import { publicUrlsAsText } from './vite-plugins/publicUrlsAsText';

export default mergeConfig(
  viteConfig,
  defineConfig({
    plugins: [publicUrlsAsText()],
    test: {
      environment: 'jsdom',
      setupFiles: ['./vitest.setup.ts'],
      exclude: [...configDefaults.exclude, 'e2e/**'],
      root: fileURLToPath(new URL('./', import.meta.url)),
      // A route or page test loads the whole page module graph cold: 4.5 s alone, up to 23 s in a full
      // parallel run (measured 2026-10-13). The commit gate already ran with this limit.
      testTimeout: 30_000,
    },
  }),
);
