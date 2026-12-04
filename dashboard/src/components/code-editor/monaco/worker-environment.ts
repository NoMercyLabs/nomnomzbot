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

// Monaco's own workers, by label: the JSON service (event tabs) gets its worker, everything else the editor
// worker. The Vue language worker is not one of these; it is created directly (register-vue-language.ts).
import EditorWorker from 'monaco-editor/editor/editor.worker.js?worker';
import JsonWorker from 'monaco-editor/language/json/json.worker.js?worker';

export function installWorkerEnvironment(): void {
  self.MonacoEnvironment = {
    getWorker: (_moduleId: string, label: string) =>
      label === 'json'
        ? new JsonWorker()
        : new EditorWorker(),
  };
}
