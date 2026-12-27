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

// A person gives a Twitch permission at the first action that needs it. An action asks here; the one
// OwnPermissionDialog in App.vue shows the question. A failed read never asks: a page that opens stays quiet.
import { onScopeDispose, ref } from 'vue';

import { ownPermissionOf } from '@/lib/errors';

// The Twitch permission the dialog asks for now, or null when it is closed.
export const askedPermission = ref<string | null>(null);

export function askForPermission(permission: string): void {
  askedPermission.value = permission;
}

// True when the action failed because the person has not given their own permission, and they are asked now.
// eslint-disable-next-line no-restricted-syntax -- takes whatever a failed action threw
export function askWhenPermissionMissing(error: unknown): boolean {
  const permission = ownPermissionOf(error);

  if (permission === undefined)
    return false;

  askForPermission(permission);

  return true;
}

const keepers = new Set<() => void>();

// Runs right before the browser leaves for Twitch, so a page can store what the person typed.
export function keepWhenLeaving(keep: () => void): void {
  keepers.add(keep);

  onScopeDispose(() => {
    keepers.delete(keep);
  });
}

export function keepTypedWork(): void {
  for (const keep of keepers) {
    keep();
  }
}
