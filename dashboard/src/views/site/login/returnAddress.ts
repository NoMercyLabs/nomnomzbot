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

// Apart from signInStart.ts: the router reads this on every start, and must not load the sign-in code for it.
export const welcomePath = '/welcome';

// An address that names no page: the person goes to /welcome, which finds out where they belong.
export function isPlainReturn(path: string): boolean {
  return path === '/app' || path === '/app/' || path === welcomePath;
}
