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

import { markers as diagnosticOfMarker } from '@volar/monaco/lib/markers.js';
import { getRequestId } from '@volar/monaco/lib/requestId.js';
import type { WorkerLanguageService } from '@volar/monaco/worker';
import { toMarkerData } from 'monaco-languageserver-types';
import type * as monaco from 'monaco-editor/editor/editor.api.js';

type MarkerApi = Pick<typeof monaco.editor, 'getModels' | 'onDidCreateModel' | 'onWillDisposeModel' | 'setModelMarkers'>;

export type WorkspaceMarkerOptions = {
  worker: monaco.editor.MonacoWebWorker<WorkerLanguageService>;
  languages: readonly string[];
  owner: string;
  /** False for a model that is only there for its types, such as the SDK declarations. */
  isChecked: (model: monaco.editor.ITextModel) => boolean;
  editor: MarkerApi;
};

// The same pause Volar's own marker pass waits after a keystroke.
const DEBOUNCE_MS = 250;

// The check of one pass is never canceled: a newer pass replaces its result instead.
const NEVER_CANCELED = {
  isCancellationRequested: false,
  onCancellationRequested: () => ({ dispose: () => undefined }),
} as const satisfies monaco.CancellationToken;

/**
 * Keeps the markers of every checked model current, whether or not an editor shows it. Volar's own
 * `activateMarkers` checks only the model on screen, so a broken file that is not open showed no problem.
 * An edit in one file can break another, so every edit checks every file again.
 */
export function activateWorkspaceMarkers(options: WorkspaceMarkerOptions) {
  const { worker, languages, owner, isChecked, editor } = options;
  const listeners = new Map<monaco.editor.ITextModel, monaco.IDisposable>();
  let pass = 0;
  let timer: ReturnType<typeof setTimeout> | undefined;

  const checkedModels = (): monaco.editor.ITextModel[] =>
    [...listeners.keys()].filter((model) => !model.isDisposed());

  async function checkOne(
    service: WorkerLanguageService,
    model: monaco.editor.ITextModel,
    current: number,
  ): Promise<void> {
    const version = model.getVersionId();
    const requestId = getRequestId(NEVER_CANCELED, service);
    const diagnostics = await service.getDiagnostics(requestId, model.uri);

    if (current !== pass || model.isDisposed() || model.getVersionId() !== version) return;

    editor.setModelMarkers(model, owner, diagnostics.map((diagnostic) => {
      const marker = toMarkerData(diagnostic);

      // Volar's quick fixes find the diagnostic of a marker through this map.
      diagnosticOfMarker.set(marker, diagnostic);

      return marker;
    }));
  }

  async function checkAll(): Promise<void> {
    const current = ++pass;
    const models = checkedModels();
    const uris = editor.getModels().map((model) => model.uri);
    const service = await worker.withSyncedResources(uris);

    await Promise.all(models.map((model) => checkOne(service, model, current)));
  }

  function schedule(): void {
    clearTimeout(timer);
    timer = setTimeout(() => void checkAll(), DEBOUNCE_MS);
  }

  function host(model: monaco.editor.ITextModel): void {
    if (!languages.includes(model.getLanguageId()) || !isChecked(model)) return;

    listeners.set(model, model.onDidChangeContent(schedule));
    schedule();
  }

  function release(model: monaco.editor.ITextModel): void {
    listeners.get(model)?.dispose();
    listeners.delete(model);
    editor.setModelMarkers(model, owner, []);
    schedule();
  }

  const subscriptions = [editor.onDidCreateModel(host), editor.onWillDisposeModel(release)];

  editor.getModels().forEach(host);

  return {
    dispose() {
      pass++;
      subscriptions.forEach((subscription) => subscription.dispose());
      [...listeners.keys()].forEach(release);
      clearTimeout(timer);
    },
  } as const satisfies monaco.IDisposable;
}
