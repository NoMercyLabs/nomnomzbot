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

import type { JsonObject } from '@/lib/json';

// What the pages and the code editor window (components/code-editor) hand each other: the files, the compile
// answer, the saved versions, a test run and a preview action.

export type EditorFiles = Record<string, string>;
export type EditorVariables = Record<string, string>;

export type BuildError = {
  code?: string;
  message: string;
  file?: string;
  line?: number;
  column?: number;
};

export type CompileFeedback = {
  ok: boolean;
  message: string;
  errors?: BuildError[];
};

export type VersionSummary = {
  id: string;
  version: number;
  validationStatus: string;
  isCurrent: boolean;
};

export type VersionsPage = { versions: VersionSummary[]; hasMore: boolean };

// A refusal may carry the compile errors with the file, line and column each one names.
export type EditorOutcome<T> = { ok: true; value: T } | {
  ok: false;
  message: string;
  errors?: BuildError[];
};

export type TestTrigger = {
  id: string;
  label: string;
  variables: EditorVariables;
};

export type TestRunRequest = {
  files: EditorFiles;
  variables: EditorVariables;
  args: string[];
  trigger: string | null;
  role: string | null;
};

export type TestRunResult = {
  success: boolean;
  durationMs: number;
  hostCallCount: number;
  error: string | null;
  chatOutput: string[];
  variablesSet: EditorVariables | null;
  timeline: {
    seq: number;
    kind: string;
    text: string;
  }[];
  console: string[] | null;
  effects: { name: string; argsPreview: string }[];
  errors?: BuildError[];
};

export type PreviewActionRequest = {
  requestId: string;
  actionType: string;
  params: JsonObject | null;
  variables: EditorVariables;
};

export type PreviewActionResult = {
  success: boolean;
  output: string | null;
  error: string | null;
  errorCode: string | null;
  variables: EditorVariables;
};

export type WidgetSize = { width: number; height: number };

/**
 * The widget an editor shows in its preview, with the settings the overlay would give it. `size` is its OBS
 * browser source; a widget without one is drawn on the full HD canvas.
 */
export type EditorWidget = {
  id: string;
  name: string;
  settings: JsonObject;
  size?: WidgetSize;
};

export type EditorHistoryRunner = {
  // The first page again, after a save added a version.
  refresh: () => Promise<EditorOutcome<VersionsPage>>;
  loadMore: () => Promise<EditorOutcome<VersionsPage>>;
  rollback: (versionId: string) => Promise<EditorOutcome<VersionsPage>>;
  // Absent where the bot cannot delete a saved version (widgets): the list then offers no Delete.
  remove?: (versionId: string) => Promise<EditorOutcome<VersionsPage>>;
};
