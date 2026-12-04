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
import type { BuildError } from '@/composables/useEditorBridge';
import type { WorkspaceModels } from './useWorkspaceModels';

/** The marker owner of build errors, apart from the language service's own markers. */
export const BUILD_MARKER_OWNER = 'nnz-build';

/** The marker owner of the line a test run threw on: a run result never clears a build error, nor the reverse. */
export const TEST_RUN_MARKER_OWNER = 'nnz-test-run';

type PlacedError = BuildError & { line: number };

export type ShowBuildErrors = (errors?: readonly BuildError[]) => void;

function isPlaced(error: BuildError): error is PlacedError {
  return Number.isInteger(error.line) && (error.line ?? 0) >= 1;
}

// An error underlines from its column to the end of its line (server editor.js showBuildErrors).
function markerOf(model: monaco.editor.ITextModel, error: PlacedError) {
  const column = Math.max(1, error.column ?? 1);

  return {
    severity: monaco.MarkerSeverity.Error,
    message: error.message,
    code: error.code,
    startLineNumber: error.line,
    startColumn: column,
    endLineNumber: error.line,
    endColumn: Math.max(model.getLineMaxColumn(error.line), column + 1),
  } as const satisfies monaco.editor.IMarkerData;
}

// The placed errors by the file they name; an error without a file belongs to the entry.
function byFile(errors: readonly BuildError[], entry: string): Map<string, PlacedError[]> {
  const files = new Map<string, PlacedError[]>();

  for (const error of errors.filter(isPlaced)) {
    const file = error.file ?? entry;

    files.set(file, [...files.get(file) ?? [], error]);
  }

  return files;
}

/**
 * Shows a compile result's build errors as Error markers on the project's files. Each call replaces the last, so
 * the next compile result clears them. An error naming a file the project lacks, or a line past its end, is skipped.
 * `owner` keeps each source of errors (a compile, a test run) apart, so one never clears the other's markers.
 */
export function useCompileMarkers(
  models: WorkspaceModels,
  entry: string,
  owner: string = BUILD_MARKER_OWNER,
): ShowBuildErrors {
  return (errors = []) => {
    const files = byFile(errors, entry);

    for (const path of models.paths.value) {
      const model = models.modelOf(path);

      if (!model) continue;

      const placed = (files.get(path) ?? []).filter((error) => error.line <= model.getLineCount());
      const markers = placed.map((error) => markerOf(model, error));

      monaco.editor.setModelMarkers(model, owner, markers);
    }
  };
}
