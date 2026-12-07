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
import { COMMAND_TRIGGER } from './test-event';

/** What the author chose in the test run form. */
export type TestRunInput = {
  trigger: string | null;
  role: string;
  // Only the values the author changed; the bot fills in the rest from its sample of the event.
  variables: EditorVariables;
  // The words after a chat command, as typed.
  args: string;
};

const WHITESPACE = /\s+/;

// Space-separated, the way chat splits a command's arguments (server editor.js parseTestRunArgs).
export function parseArgs(text: string): string[] {
  const trimmed = text.trim();

  return trimmed.length === 0
    ? []
    : trimmed.split(WHITESPACE);
}

export function toTestRunRequest(input: TestRunInput, files: EditorFiles) {
  // Words typed for a command stay in the form while another event is picked, but a follow has none.
  const takesWords = input.trigger === null || input.trigger === COMMAND_TRIGGER;

  return {
    files,
    variables: { ...input.variables },
    args: takesWords
      ? parseArgs(input.args)
      : [],
    trigger: input.trigger,
    role: input.role || null,
  } as const satisfies TestRunRequest;
}
