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
import { fileURLToPath, URL } from 'node:url';

import type { Plugin } from 'vite';

import { joinSdk } from '../src/components/code-editor/preview/sdk-source';

// The homepage widgets (widget-demo.html) load the preview SDK as a static file: the bot's own server sends
// script-src 'self', which blocks inline scripts. The dev server serves the file; the build writes it.
const fileName = 'widget-demo-sdk.js';

function server(path: string): string {
  return readFileSync(fileURLToPath(new URL(`../../server/src/${path}`, import.meta.url)), 'utf8');
}

function sdkFile(): string {
  return joinSdk({
    settingsValues: server('NomNomzBot.Infrastructure/Content/Widgets/Html/settings-values.js'),
    projectFiles: server('NomNomzBot.Infrastructure/Content/Widgets/Html/project-files.js'),
    look: server('NomNomzBot.Infrastructure/Content/Widgets/Theme/overlay-look.js'),
    stub: server('NomNomzBot.Api/Assets/editor/preview-sdk.js'),
  });
}

export function widgetDemoSdk(): Plugin {
  return {
    name: 'nnz:widget-demo-sdk',
    configureServer(dev) {
      dev.middlewares.use(`/${fileName}`, (_request, response) => {
        response.setHeader('Content-Type', 'text/javascript; charset=utf-8');
        response.end(sdkFile());
      });
    },
    generateBundle() {
      this.emitFile({ type: 'asset', fileName, source: sdkFile() });
    },
  };
}
