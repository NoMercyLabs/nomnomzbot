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

import typescript from "@rollup/plugin-typescript";
import resolve from "@rollup/plugin-node-resolve";
import commonjs from "@rollup/plugin-commonjs";
import json from "@rollup/plugin-json";
import { sharedUi } from "../shared/build/sharedUi.mjs";

const pluginFolder = "bot.nomnomzbot.streamdeck.steps.sdPlugin";

export default {
  input: "src/plugin.ts",
  output: {
    file: `${pluginFolder}/bin/plugin.js`,
    format: "es",
    sourcemap: true,
  },
  plugins: [typescript(), resolve(), commonjs(), json(), sharedUi(pluginFolder)],
};
