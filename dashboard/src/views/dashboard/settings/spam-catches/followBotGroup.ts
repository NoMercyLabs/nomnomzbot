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

import type { FollowBotBlock } from '@/api/spamCatches';

// The accounts of one follow spike, which are restored together.
export type FollowBotGroup = {
  batchId: string;
  accounts: [FollowBotBlock, ...FollowBotBlock[]];
  // The list ends inside this group: the next page can hold more of its accounts.
  partial: boolean;
};

export type FollowBotGroupState = 'watched' | 'blocked' | 'mixed' | 'restored';

// Groups the loaded rows by spike, in the order of the list.
export function groupBySpike(
  blocks: readonly FollowBotBlock[],
  hasMore: boolean,
): FollowBotGroup[] {
  const groups = new Map<string, FollowBotGroup>();

  for (const block of blocks) {
    const group = groups.get(block.batchId);

    if (group) {
      group.accounts.push(block);
    } else {
      groups.set(block.batchId, {
        batchId: block.batchId,
        accounts: [block],
        partial: false,
      });
    }
  }

  const last = groups.get(blocks.at(-1)?.batchId ?? '');

  if (last) {
    last.partial = hasMore;
  }

  return [...groups.values()];
}

export function stateOf({ accounts }: FollowBotGroup): FollowBotGroupState {
  if (accounts[0].wasDryRun)
    return 'watched';

  const restored = accounts.filter((account) => account.restoredAt).length;

  if (restored === 0)
    return 'blocked';

  return restored === accounts.length
    ? 'restored'
    : 'mixed';
}
