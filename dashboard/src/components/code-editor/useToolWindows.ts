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

// Which tool window is open on each side of the editor, the way WebStorm and Rider keep it (Stoney, 2026-12-06: "more
// pannelized like webstorm and rider" with "a proper iconized sidebar that helps to tab tooling"). One window per
// side; pressing the open one's icon closes it. The choice is kept per browser.
import { useLocalStorage } from '@vueuse/core';
import { type Component, computed, ref } from 'vue';

export type ToolId =
  'project' | 'search' | 'run' | 'settings' | 'sdk' | 'history' | 'problems' | 'console' | 'aside';

export type ToolSide = 'left' | 'bottom' | 'right';

// Where the editor sits: on its own page, or as the visual editor's code mode.
export type ToolScope = 'editor' | 'embedded';

// One tool window as its stripe icon and its window header show it.
export type ToolEntry = {
  id: ToolId;
  label: string;
  // The name with its shortcut, for the stripe's tooltip.
  tooltip: string;
  icon: Component;
  // A count on the icon, such as the errors on Problems; zero shows none.
  badge?: number;
};

export const TOOL_SIDE = {
  project: 'left',
  search: 'left',
  run: 'left',
  settings: 'left',
  sdk: 'left',
  history: 'left',
  problems: 'bottom',
  console: 'bottom',
  aside: 'right',
} as const satisfies Record<ToolId, ToolSide>;

// On a phone the editor and each tool window take the whole screen, one at a time.
export type PhoneView = 'editor' | ToolId;

// A closed side is kept as 'none': useLocalStorage drops the key on null and then reads its default back, which
// opened the window again.
const CLOSED = 'none';

// The editor on the overlays page and the editor inside the visual editor keep their windows apart: the preview is
// open the first time code mode opens, whatever the other one was left at.
const STORAGE_PREFIX = {
  editor: 'nnz.editor.tool',
  embedded: 'nnz.visualEditor.tool',
} as const satisfies Record<ToolScope, string>;

function sideWindow(scope: ToolScope, side: ToolSide, initial: ToolId) {
  const stored = useLocalStorage<ToolId | typeof CLOSED>(`${STORAGE_PREFIX[scope]}.${side}`, initial);

  return computed<ToolId | null>({
    get: () =>
      stored.value === CLOSED
        ? null
        : stored.value,
    set: (tool) => {
      stored.value = tool ?? CLOSED;
    },
  });
}

export function useToolWindows(scope: ToolScope = 'editor') {
  const left = sideWindow(scope, 'left', 'project');
  const bottom = sideWindow(scope, 'bottom', 'problems');
  const right = sideWindow(scope, 'right', 'aside');
  const phone = ref<PhoneView>('editor');
  const sides = {
    left,
    bottom,
    right,
  } as const;

  function isOpen(tool: ToolId): boolean {
    return sides[TOOL_SIDE[tool]].value === tool;
  }

  function open(tool: ToolId): void {
    sides[TOOL_SIDE[tool]].value = tool;
    phone.value = tool;
  }

  function toggle(tool: ToolId): void {
    if (isOpen(tool)) {
      sides[TOOL_SIDE[tool]].value = null;

      return;
    }

    open(tool);
  }

  function show(view: PhoneView): void {
    if (view === 'editor') {
      phone.value = 'editor';

      return;
    }

    open(view);
  }

  return {
    left,
    bottom,
    right,
    phone,
    isOpen,
    open,
    toggle,
    show,
  } as const;
}

export type ToolWindows = ReturnType<typeof useToolWindows>;
