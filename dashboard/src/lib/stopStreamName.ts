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

// A hotkey name is free text. These words say pressing it ends the stream, so the page asks first.
const STOPS_STREAM = /\b(stop|end)[\s_.-]*((the|de)[\s_.-]+)?stream(ing)?(?![a-z])/i;

export function namesStopStream(name: string): boolean {
  return STOPS_STREAM.test(name);
}
