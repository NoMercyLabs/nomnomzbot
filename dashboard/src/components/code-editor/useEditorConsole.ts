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

import { shallowRef, type ShallowRef } from 'vue';

export const CONSOLE_LEVELS = ['log', 'info', 'warn', 'error', 'debug'] as const;

export type ConsoleLevel = (typeof CONSOLE_LEVELS)[number];

/** One console call: its text raw, `where` as `file:line` when known, `at` in epoch milliseconds. */
export type ConsoleEntry = {
  level: string;
  text: string;
  where?: string;
  at?: number;
};

export type ConsoleRow = {
  id: number;
  level: ConsoleLevel;
  text: string;
  where: string;
  at: number;
};

export type EditorConsole = {
  rows: ShallowRef<readonly ConsoleRow[]>;
  add: (entry: ConsoleEntry) => void;
  clear: () => void;
};

// A log loop keeps only the newest rows (server preview.js CONSOLE_MAX_ROWS).
export const CONSOLE_MAX_ROWS = 500;

function levelOf(level: string): ConsoleLevel {
  return CONSOLE_LEVELS.find((known) => known === level) ?? 'log';
}

/** The console panel's rows: every console call of a run, newest last; an unknown level shows as log. */
export function useEditorConsole() {
  const rows = shallowRef<readonly ConsoleRow[]>([]);
  let nextId = 0;

  function add(entry: ConsoleEntry): void {
    nextId += 1;

    const row = {
      id: nextId,
      level: levelOf(entry.level),
      text: entry.text,
      where: entry.where ?? '',
      at: entry.at ?? Date.now(),
    } as const satisfies ConsoleRow;

    rows.value = [...rows.value, row].slice(-CONSOLE_MAX_ROWS);
  }

  function clear(): void {
    rows.value = [];
  }

  return {
    rows,
    add,
    clear,
  } as const satisfies EditorConsole;
}
