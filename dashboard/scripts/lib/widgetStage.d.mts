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

// What crosses into the browser is typed as plain objects: the recursive sample type is too deep
// for Playwright to unpack there.
/** The empty page a widget frame is put in. */
export const harness: string;

interface RenderTarget {
  source: string;
  entry: string;
  settings?: object;
  stats?: object | null;
  frameAddress?: string | null;
}

/** Runs inside the browser: pass it to `page.evaluate`. */
export function renderInPage(target: RenderTarget): Promise<void>;

/** Runs inside the browser: pass it to `page.evaluate`. */
export function fire(event: [type: string, data: object]): void;
