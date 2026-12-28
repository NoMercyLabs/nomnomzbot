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

import { cpSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

const sharedUiFolder = fileURLToPath(new URL("../ui", import.meta.url));

/** Rollup plugin: copies `shared/ui` into the plugin folder, the only place its settings pages can load from. */
export function sharedUi(pluginFolder) {
  return {
    name: "shared-ui",
    writeBundle() {
      cpSync(sharedUiFolder, join(pluginFolder, "ui"), { recursive: true });
    },
  };
}
