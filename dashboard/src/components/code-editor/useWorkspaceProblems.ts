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

import * as monaco from 'monaco-editor/editor/editor.api.js';
import { onScopeDispose, shallowRef, watch, type ShallowRef } from 'vue';

import { compareText } from '@/lib/order';

import type { WorkspaceModels } from './useWorkspaceModels';

/** The files whose markers are listed: the code files, and the event tabs while they are open. */
export type ProblemFiles = {
  paths: () => readonly string[];
  modelOf: WorkspaceModels['modelOf'];
};

export type ProblemSeverity = 'error' | 'warning' | 'info';

export type Problem = {
  path: string;
  line: number;
  column: number;
  severity: ProblemSeverity;
  message: string;
  code: string;
};

const SEVERITY = new Map<monaco.MarkerSeverity, ProblemSeverity>([
  [monaco.MarkerSeverity.Error, 'error'],
  [monaco.MarkerSeverity.Warning, 'warning'],
  [monaco.MarkerSeverity.Info, 'info'],
]);

function codeOf(marker: monaco.editor.IMarker): string {
  return typeof marker.code === 'object'
    ? marker.code.value
    : marker.code ?? '';
}

// A hint (an unused name, drawn faded in the code) is not a problem: the server editor never listed one.
function toProblem(path: string, marker: monaco.editor.IMarker): Problem | undefined {
  const severity = SEVERITY.get(marker.severity);

  return severity && {
    path,
    line: marker.startLineNumber,
    column: marker.startColumn,
    severity,
    message: marker.message,
    code: codeOf(marker),
  };
}

function byPlace(a: Problem, b: Problem): number {
  return compareText(a.path, b.path) || a.line - b.line || a.column - b.column;
}

/** The markers of the project's files, kept current as the language service reports. */
export function useWorkspaceProblems(files: ProblemFiles): ShallowRef<readonly Problem[]> {
  const problems = shallowRef<readonly Problem[]>([]);

  function collect(): void {
    problems.value = files.paths()
      .flatMap((path) => {
        const uri = files.modelOf(path)?.uri;
        const markers = uri
          ? monaco.editor.getModelMarkers({ resource: uri })
          : [];

        return markers.map((marker) => toProblem(path, marker));
      })
      .filter((problem) => problem !== undefined)
      .sort(byPlace);
  }

  const subscription = monaco.editor.onDidChangeMarkers(collect);

  onScopeDispose(() => subscription.dispose());
  // A file that opens or closes (an event tab) changes the list even when no marker changed.
  watch(files.paths, collect);
  collect();

  return problems;
}
