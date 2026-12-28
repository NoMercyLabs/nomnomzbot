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

// jsdom has no matchMedia, so a page under test would always lay out as a phone. setWidth gives the window
// a width: matchMedia answers min-width and max-width queries against it, and no other query.
export function setWidth(width: number): void {
  // A board measures itself; jsdom has no layout, so it starts from the window width.
  window.innerWidth = width;

  window.matchMedia = ((query: string): MediaQueryList => {
    return {
      matches: fitsWidth(query, width),
      media: query,
      addEventListener: () => {},
      removeEventListener: () => {},
      dispatchEvent: () => false,
      onchange: null,
    } as Partial<MediaQueryList> as MediaQueryList;
  }) as typeof window.matchMedia;
}

function fitsWidth(query: string, width: number): boolean {
  const bounds = [...query.matchAll(/(min|max)-width:\s*(\d+(?:\.\d+)?)px/g)];
  const holds = (bound: RegExpMatchArray): boolean =>
    bound[1] === 'min'
      ? width >= Number(bound[2])
      : width <= Number(bound[2]);

  return bounds.length > 0 && bounds.every(holds);
}

export const laptopWidth = 1280;
export const phoneWidth = 390;
