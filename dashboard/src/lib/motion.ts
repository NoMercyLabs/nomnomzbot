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

// The one mark for less motion: html[data-rd-motion='reduce']. useLessMotion.ts decides it, styles/readability.css
// stops every CSS movement under it, and code that moves something itself asks lessMotion().
const mark = 'data-rd-motion';
const reduce = 'reduce';

export function showLessMotion(less: boolean): void {
  if (less) {
    document.documentElement.setAttribute(mark, reduce);
  } else {
    document.documentElement.removeAttribute(mark);
  }
}

export function lessMotion(): boolean {
  return document.documentElement.getAttribute(mark) === reduce;
}

// For scrollTo and scrollIntoView: a scroll that glides, or one that jumps.
export function scrollMotion(): ScrollBehavior {
  return lessMotion()
    ? 'instant'
    : 'smooth';
}
