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

// ESLint and its plugins read these while they load. Imported first, before any of them.
globalThis.process ??= {
  env: {},
  argv: [],
  versions: {},
  platform: 'browser',
  cwd: () => '/',
  emitWarning: () => undefined,
};
