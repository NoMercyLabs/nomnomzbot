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

import { reactive, shallowRef, type ShallowRef } from 'vue';
import type {
  BuildError,
  EditorFiles,
  EditorOutcome,
  TestRunRequest,
  TestRunResult,
} from '@/composables/useEditorBridge';
import { toTestRunRequest, type TestRunInput } from './test-run-request';
import type { EditorConsole } from './useEditorConsole';

export type TestRunner = (request: TestRunRequest) => Promise<EditorOutcome<TestRunResult>>;

// `refused`: the host could not run it at all; its message may be empty, the panel then names the failure.
export type TestRunState =
  | { kind: 'idle' } |
  { kind: 'running' } |
  { kind: 'refused'; message: string } |
  { kind: 'done'; result: TestRunResult };

export type TestRun = {
  input: TestRunInput;
  state: ShallowRef<TestRunState>;
  // The line the last finished run threw on; empty after a clean run.
  errors: ShallowRef<readonly BuildError[]>;
  start: () => Promise<void>;
};

// The run reports console text only, so each line is a log row (server editor.js showTestRunResult).
function consoleLinesOf(result: TestRunResult): string[] {
  if (result.timeline.length === 0)
    return result.console ?? [];

  return result.timeline
    .filter((row) => row.kind === 'console')
    .map((row) => row.text);
}

/**
 * A test run of the files as they are in the editor now, unsaved edits included: nothing is saved and nothing goes
 * live. Each run empties the console first and fills it with the run's console lines.
 */
export function useTestRun(runner: TestRunner, files: () => EditorFiles, output: EditorConsole) {
  const input = reactive<TestRunInput>({
    trigger: null,
    role: 'viewer',
    variables: {},
    args: '',
  });
  const state = shallowRef<TestRunState>({ kind: 'idle' });
  const errors = shallowRef<readonly BuildError[]>([]);

  function finish(result: TestRunResult): void {
    errors.value = result.errors ?? [];

    for (const text of consoleLinesOf(result)) {
      output.add({ level: 'log', text });
    }

    state.value = { kind: 'done', result };
  }

  async function start(): Promise<void> {
    if (state.value.kind === 'running') return;

    state.value = { kind: 'running' };
    errors.value = [];
    output.clear();

    try {
      const request = toTestRunRequest(input, files());
      const outcome = await runner(request);

      if (outcome.ok) {
        finish(outcome.value);
      } else {
        errors.value = outcome.errors ?? [];
        state.value = { kind: 'refused', message: outcome.message };
      }
    } catch (error) {
      const message = error instanceof Error
        ? error.message
        : '';

      state.value = { kind: 'refused', message };
    }
  }

  return {
    input,
    state,
    errors,
    start,
  } as const satisfies TestRun;
}
