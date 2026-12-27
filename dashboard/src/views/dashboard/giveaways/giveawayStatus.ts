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

import type { GiveawayAction } from '@/api/giveaways';
import type { StatusTone } from '@/components/layout/StatusBadge.vue';

export type GiveawaySort = 'created' | 'name' | 'entries';
export type CodePoolSort = 'name' | 'available';

// Taking entries reads live, a drawn giveaway reads ok, a draft, a closed or an archived one reads off.
export function statusTone(status: string): StatusTone {
  if (status === 'open')
    return 'live';

  if (status === 'drawn')
    return 'ok';

  return 'off';
}

// The steps that fit a status, in button order. The last one is the step the page leads with.
export function actionsFor(status: string): GiveawayAction[] {
  if (status === 'draft')
    return ['open'];

  if (status === 'open')
    return ['close', 'draw'];

  if (status === 'closed')
    return ['open', 'draw'];

  return [];
}
