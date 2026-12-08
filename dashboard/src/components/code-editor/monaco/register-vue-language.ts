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

import type { WorkerLanguageService } from '@volar/monaco/worker';
import { activateAutoInsertion, registerProviders } from '@volar/monaco';
import * as monaco from 'monaco-editor/editor/editor.api.js';
import './monaco-features';
import type { SdkTextReader } from './sdk-texts';
import VueWorker from './vue.worker?worker';
import type { EditorContext } from '../editor-languages';
import type { LanguageServices } from '../workspace-language';
import { installWorkerEnvironment } from './worker-environment';
import { activateWorkspaceMarkers } from './workspace-markers';

const LANGUAGE_IDS = ['vue', 'typescript', 'javascript'];
const MARKERS_OWNER = 'vue';

const nothing = { dispose: () => undefined } as const satisfies monaco.IDisposable;

// The strict rules are the one layout (strict-rules.ts). Vue's own formatter put every attribute back on one line,
// with tabs, when a closing tag was pasted (Stoney 2026-12-08: "pasting the end tag caused this madness...").
const WITHOUT_FORMATTER = {
  ...monaco.languages,
  registerDocumentFormattingEditProvider: () => nothing,
  registerDocumentRangeFormattingEditProvider: () => nothing,
  registerOnTypeFormattingEditProvider: () => nothing,
} as const satisfies typeof monaco.languages;

/** Virtual files for the Vue language worker, by absolute path (for example `/sdk/nnz.d.ts`). */
export type VirtualFiles = Readonly<Record<string, string>>;

/**
 * Registers the Vue, TypeScript and JavaScript languages on Monaco and backs them with
 * the Volar Vue language service. Declaration files go in as virtual models so the
 * TypeScript program picks them up as roots.
 */
export async function registerVueLanguage(
  declarations: VirtualFiles = {},
  context: EditorContext = 'widget',
): Promise<LanguageServices> {
  installWorkerEnvironment();
  monaco.languages.register({ id: 'vue', extensions: ['.vue'] });
  monaco.languages.register({ id: 'typescript', extensions: ['.ts'] });
  monaco.languages.register({ id: 'javascript', extensions: ['.js'] });

  const declarationModels = Object.entries(declarations).map(([path, text]) =>
    monaco.editor.createModel(text, 'typescript', monaco.Uri.file(path)),
  );

  // The worker reads its compiler options from its name: Monaco's worker API carries no create data.
  const worker = monaco.editor.createWebWorker<WorkerLanguageService & SdkTextReader>({
    worker: new VueWorker({ name: context }),
  });

  const getSyncUris = (): monaco.Uri[] => monaco.editor.getModels().map((model) => model.uri);
  const declarationUris = new Set(declarationModels.map((model) => model.uri.toString()));
  const markers = activateWorkspaceMarkers({
    worker,
    languages: LANGUAGE_IDS,
    owner: MARKERS_OWNER,
    isChecked: (model) => !declarationUris.has(model.uri.toString()),
    editor: monaco.editor,
  });
  const autoInsertion = activateAutoInsertion(worker, LANGUAGE_IDS, getSyncUris, monaco.editor);
  const providers = await registerProviders(worker, LANGUAGE_IDS, getSyncUris, WITHOUT_FORMATTER);

  return {
    async sdkTexts(uri) {
      const service = await worker.withSyncedResources([uri]);

      return await service.getSdkTexts(uri.toString());
    },
    dispose() {
      providers.dispose();
      autoInsertion.dispose();
      markers.dispose();
      worker.dispose();
      declarationModels.forEach((model) => model.dispose());
    },
  };
}
