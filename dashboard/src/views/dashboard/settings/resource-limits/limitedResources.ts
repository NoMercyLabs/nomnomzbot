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

import { planLimitKeys } from '../billing/planLimits';

// Every limit the bot enforces, as LimitedResourceRegistry.cs declares them. No endpoint lists them.
export const limitedResources = [
  ...planLimitKeys,
  'custom_commands',
  'timers',
  'response_variations_per_trigger',
] as const satisfies readonly string[];

// The names of the limits live with the Resource limits page; another page that shows them loads them first.
export const limitWords = (locale: string) => import(`./i18n/${locale}.json`);
