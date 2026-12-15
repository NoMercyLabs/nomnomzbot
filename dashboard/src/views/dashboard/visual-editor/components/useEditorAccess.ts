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

import { computed, type ComputedRef } from 'vue';

import { useCan } from '@/composables/useCan';

import type { Selection } from './useSceneLayers';

// What each kind of editor layer needs from the bot, the same keys its save route holds:
// an OBS layer goes through OBS control (POST scene-layout/edits), a widget through widgets (PUT widgets/{id}/project).
const LAYER_ACTION = {
  obs: 'obs:control',
  widget: 'widget:write',
} as const satisfies Record<Selection['type'], string>;

export type EditorAccess = {
  // The person may change widgets: add one, hide or show it, open its code.
  canEditWidgets: ComputedRef<boolean>;
  // The person may change OBS layers.
  canEditObs: ComputedRef<boolean>;
  // The person may change this kind of layer.
  canEditLayer: (kind: Selection['type']) => boolean;
};

// The one place the visual editor asks what the person may write. A write control shows only when this says yes.
export function useEditorAccess() {
  const { can } = useCan();

  function canEditLayer(kind: Selection['type']): boolean {
    return can(LAYER_ACTION[kind]);
  }

  return {
    canEditWidgets: computed(() => canEditLayer('widget')),
    canEditObs: computed(() => canEditLayer('obs')),
    canEditLayer,
  } as const satisfies EditorAccess;
}
