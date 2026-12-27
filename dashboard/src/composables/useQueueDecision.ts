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

// Allow and Deny on a held review-queue item, wherever it shows (the Home review queue, the chat feed).
import { useEventListener } from '@vueuse/core';
import { onBeforeUnmount, type MaybeRefOrGetter } from 'vue';

import { useResolveQueueItem } from '@/api/home';

import { DEFAULT_UNDO_MS } from './useInlineFlow';

export function useQueueDecision(channelId: MaybeRefOrGetter<string | null>) {
  const resolve = useResolveQueueItem(channelId);
  // A deny waits out the undo time before it reaches Twitch, so Undo only has to cancel the timer.
  const pendingDenies = new Map<string, ReturnType<typeof setTimeout>>();

  function allow(queueItemId: string): void {
    resolve.mutate({ queueItemId, action: 'approve' });
  }

  function sendDeny(queueItemId: string): void {
    pendingDenies.delete(queueItemId);
    resolve.mutate({ queueItemId, action: 'deny' });
  }

  function holdDeny(queueItemId: string): void {
    pendingDenies.set(queueItemId, setTimeout(() => sendDeny(queueItemId), DEFAULT_UNDO_MS));
  }

  function cancelDeny(queueItemId: string): void {
    clearTimeout(pendingDenies.get(queueItemId));
    pendingDenies.delete(queueItemId);
  }

  function sendPendingDenies(): void {
    [...pendingDenies.keys()].forEach((queueItemId) => {
      clearTimeout(pendingDenies.get(queueItemId));
      sendDeny(queueItemId);
    });
  }

  // Leaving the page does not take back a deny the person already made. A refresh or a closed tab unmounts
  // nothing, so the browser's own signal sends them too.
  onBeforeUnmount(sendPendingDenies);
  useEventListener(window, 'pagehide', sendPendingDenies);

  return {
    allow,
    holdDeny,
    cancelDeny,
  } as const;
}
