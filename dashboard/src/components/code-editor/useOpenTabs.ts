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
// The tabs over the code, as in WebStorm: a file gets a tab when it is opened and keeps it until it is closed.
// A file that was never opened has no tab. The editor always shows a file, so the last tab stays.
import { computed, ref, watch, type ComputedRef, type Ref } from 'vue';

export type OpenTabs = {
  paths: ComputedRef<readonly string[]>;
  canClose: ComputedRef<boolean>;
  close: (path: string) => void;
  rename: (from: string, to: string) => void;
};

export function useOpenTabs(active: Ref<string>, available: () => readonly string[]) {
  const opened = ref<string[]>(active.value === ''
    ? []
    : [active.value]);

  watch(active, (path: string): void => {
    if (path !== '' && !opened.value.includes(path)) {
      opened.value = [...opened.value, path];
    }
  });

  // A deleted file loses its tab.
  const paths = computed<readonly string[]>(() => {
    const existing = available();

    return opened.value.filter((path) =>
      existing.includes(path));
  });

  const canClose = computed<boolean>(() => paths.value.length > 1);

  function close(path: string): void {
    const index = paths.value.indexOf(path);

    if (!canClose.value || index === -1) return;

    // The tab in view gives way to its right neighbor, or else its left one.
    if (active.value === path) {
      active.value = paths.value[index + 1] ?? paths.value[index - 1] ?? '';
    }

    opened.value = opened.value.filter((entry) =>
      entry !== path);
  }

  function rename(from: string, to: string): void {
    opened.value = opened.value.map((entry) =>
      entry === from
        ? to
        : entry);
  }

  return {
    paths,
    canClose,
    close,
    rename,
  } as const satisfies OpenTabs;
}
