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

export type SampleValue =
  | string |
  number |
  boolean |
  null |
  SampleValue[] |
  { [key: string]: SampleValue };

/** The event's name, its data, and the milliseconds a picture run waits after it. */
export type SampleEvent = [type: string, data: SampleValue, after?: number];

export interface WidgetSample {
  file: string;
  settings?: Record<string, SampleValue>;
  stats?: SampleValue;
  served?: boolean;
  /** An element that has to be there before the second event is sent. */
  readyAfterFirst?: string;
  wholeCardsIn?: string;
  events: SampleEvent[];
  stillAfter: number;
}

export function widgetSamples(address: string): {
  basePictures: Record<string, WidgetSample>;
  checkOnly: Record<string, WidgetSample>;
  pictureOnly: Record<string, WidgetSample>;
  platformEvents: SampleEvent[];
};

interface RoutedPage {
  route: import('@playwright/test').Page['route'];
  evaluate: import('@playwright/test').Page['evaluate'];
}

export function routeWidgetFiles(
  page: RoutedPage,
  address: string,
  dashboard: string,
): Promise<void>;

export function routeBlankPictures(page: RoutedPage): Promise<void>;
