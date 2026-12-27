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

export type Backdrop = (x: number, y: number) => number[];

export interface TextShots {
  shown: Uint8Array;
  hidden: Uint8Array;
  black: Uint8Array;
  white: Uint8Array;
}

export interface TextBox {
  left: number;
  top: number;
  right: number;
  bottom: number;
}

export const MOST_UNREADABLE: number;

export const BACKDROPS: {
  light: Backdrop;
  busy: Backdrop;
};

export function unreadableShare(
  shots: TextShots,
  width: number,
  box: TextBox,
  backdrop: Backdrop,
): number | null;
