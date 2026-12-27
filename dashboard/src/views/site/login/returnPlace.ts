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

import type { RouteLocationResolved } from 'vue-router';

export type ReturnPlace = 'channel' | 'chat' | 'dashboard';

// The page a sign-in goes back to, as a person knows it: a words key under site.login.returnTo, or null for a
// page without such a name. The name of every chat page ends in "-chat".
export function returnPlace(route: RouteLocationResolved): ReturnPlace | null {
  const name = String(route.name);

  if (name.endsWith('-chat'))
    return 'chat';

  if (name === 'viewer-me')
    return 'channel';

  return route.matched.some((record) => record.path.startsWith('/app'))
    ? 'dashboard'
    : null;
}
