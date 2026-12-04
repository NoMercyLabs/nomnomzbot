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

import type { EditorFiles, EditorVariables, TestRunRequest } from '@/composables/useEditorBridge';

/** What the author typed in the test run form, as typed. */
export type TestRunInput = {
  trigger: string | null;
  role: string;
  variables: string;
  args: string;
};

const WHITESPACE = /\s+/;

// One key=value per line; a line without `=` or without a key is skipped (server editor.js parseTestRunVariables).
export function parseVariables(text: string): EditorVariables {
  const variables: EditorVariables = {};

  for (const line of text.split('\n').map((raw) => raw.trim())) {
    const split = line.indexOf('=');
    const key = line.slice(0, Math.max(split, 0)).trim();

    if (split < 0 || !key) continue;

    variables[key] = line.slice(split + 1).trim();
  }

  return variables;
}

// Space-separated, the way chat splits a command's arguments (server editor.js parseTestRunArgs).
export function parseArgs(text: string): string[] {
  const trimmed = text.trim();

  return trimmed.length === 0
    ? []
    : trimmed.split(WHITESPACE);
}

// The variables box text of a trigger sample: one key=value per line.
export function variablesText(variables: EditorVariables): string {
  return Object.entries(variables)
    .map(([key, value]) => `${key}=${value}`)
    .join('\n');
}

export function toTestRunRequest(input: TestRunInput, files: EditorFiles) {
  return {
    files,
    variables: parseVariables(input.variables),
    args: parseArgs(input.args),
    trigger: input.trigger,
    role: input.role || null,
  } as const satisfies TestRunRequest;
}
