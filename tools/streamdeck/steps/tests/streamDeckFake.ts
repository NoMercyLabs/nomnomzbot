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

// The Stream Deck software as the plugin sees it. It imports nothing: a test's mock factory loads
// this file, and an import that reaches the Stream Deck library would wait on that same factory.

/** What the plugin logged and what it sent to the settings page. */
export const logged: string[] = [];
export const sentToSettings: Record<string, unknown>[] = [];

export const streamDeckFake = {
  logger: { info: (line: string) => logged.push(line), warn: (line: string) => logged.push(line) },
  settings: {
    getGlobalSettings: () => Promise.resolve({}),
    setGlobalSettings: () => Promise.resolve(),
  },
  ui: {
    action: { id: "key-1" },
    sendToPropertyInspector: (message: Record<string, unknown>) => {
      sentToSettings.push(message);
      return Promise.resolve();
    },
  },
};
