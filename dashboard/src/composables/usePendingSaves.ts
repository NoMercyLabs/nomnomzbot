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

import { computed, inject, onScopeDispose, provide, shallowReactive, type InjectionKey } from 'vue';

// A part of a form that keeps its own thing (the steps of a picked pipeline) joins the form's one Save and
// Discard, so a form never shows a second Save (owner 2026-12-06: "why are there 2 save buttons?").
export type PendingSave = {
  dirty: () => boolean;
  // Saves the part; false when it failed and the form's own save must not go on.
  save: () => Promise<boolean>;
  discard: () => void;
};

const key: InjectionKey<Set<PendingSave>> = Symbol('pending-saves');

// The form side: its Save runs saveAll first, its Discard runs discardAll, and dirty joins its own.
export function providePendingSaves() {
  const parts = shallowReactive(new Set<PendingSave>());

  provide(key, parts);

  async function saveAll(): Promise<boolean> {
    for (const part of parts) {
      if (part.dirty() && !(await part.save()))
        return false;
    }

    return true;
  }

  function discardAll(): void {
    for (const part of parts) {
      part.discard();
    }
  }

  return {
    dirty: computed<boolean>(() => [...parts].some((part) => part.dirty())),
    saveAll,
    discardAll,
  };
}

// The part side: true when a form took it in, so the part shows no Save or Discard of its own.
export function joinPendingSaves(part: PendingSave): boolean {
  const parts = inject(key, null);

  if (parts === null)
    return false;

  parts.add(part);

  onScopeDispose(() => {
    parts.delete(part);
  });

  return true;
}
