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

import type { Api } from '@vitejs/plugin-vue';
import type { Plugin } from 'vite';

/**
 * A template URL such as src="/brand/x.webp" stays plain text, as the built app renders it. For the tests:
 * the Vue plugin turns it into an import, and Vitest on Windows cannot load it (its file:/// address has no
 * drive letter).
 */
export function publicUrlsAsText(): Plugin {
  return {
    name: 'nnz-public-urls-as-text',
    configResolved(config) {
      const vue = config.plugins.find((plugin): plugin is Plugin<Api> => plugin.name === 'vite:vue');

      if (vue?.api === undefined)
        throw new Error('The Vue plugin is missing, so public URLs in templates cannot be kept as text.');

      const { options } = vue.api;
      const template = { ...options.template, transformAssetUrls: { includeAbsolute: false } };

      vue.api.options = { ...options, template };
    },
  };
}
