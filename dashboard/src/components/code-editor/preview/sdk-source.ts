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

// How the preview SDK is put together from its server files. Shared by the editor preview (preview-sdk.ts) and the
// build step that writes it as a static file for the homepage widgets (vite-plugins/widgetDemoSdk.ts). No imports:
// the Vite config loads this file in Node.

export type SdkParts = {
  settingsValues: string;
  projectFiles: string;
  look: string;
  stub: string;
};

// The live SDK's look script needs these two names around it. It styles the page at once, before the widget runs.
function lookScript(look: string): string {
  return [
    '(function () {',
    'var params = new URLSearchParams("");',
    'var currentSettings = window.WIDGET_SETTINGS;',
    look,
    'window.__nnzApplyLook = applyTheme;',
    'applyTheme(currentSettings);',
    '})();',
  ].join('\n');
}

export function joinSdk(parts: SdkParts): string {
  return [parts.settingsValues, parts.projectFiles, lookScript(parts.look), parts.stub].join('\n');
}
