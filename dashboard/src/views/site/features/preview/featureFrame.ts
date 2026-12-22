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

// What the features page and its live page frame (feature-preview.html) say to each other.

// The size the dashboard page is drawn at inside the frame; the stage scales it down to its own width.
export const FRAME = { width: 1640, height: 1025 } as const;

// The same on a narrow screen: the size of a phone, where the dashboard draws its phone layout. A desktop page
// scaled down to a phone's width cannot be read.
export const PHONE_FRAME = { width: 390, height: 700 } as const;

// The frame says this once its page has drawn.
export const readyNote = { nnzFeatureReady: true } as const;

export function frameAddress(feature: string): string {
  return `/feature-preview.html?feature=${encodeURIComponent(feature)}`;
}

// The features page asks the frame for another feature's page.
export function askFor(feature: string) {
  return { nnzFeature: feature } as const satisfies { nnzFeature: string };
}

export function isReadyNote(event: MessageEvent<{ nnzFeatureReady?: boolean } | null>): boolean {
  return event.data?.nnzFeatureReady === true;
}

type Ask = { nnzFeature?: string };

export function askedFeature(event: MessageEvent<Ask | null>): string | undefined {
  return event.data?.nnzFeature;
}
