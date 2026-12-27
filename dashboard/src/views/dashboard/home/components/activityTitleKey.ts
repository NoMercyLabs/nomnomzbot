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

// The title of the home activity card. A channel with no recorded stream has no "last stream" to name.
export function activityTitleKey(live: boolean, noStream: boolean): string {
  if (live)
    return 'dashboard.home.activity.live';

  if (noStream)
    return 'dashboard.home.activity.recent';

  return 'dashboard.home.activity.offline';
}
