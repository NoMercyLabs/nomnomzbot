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

// Test-only page for e2e/code-editor-type-checking.spec.ts: the workspace without the API. Query switches:
// `?setup=off` leaves the language services out (to show each check fails without them), `?theme=light`.
import '@/styles/main.css';
import * as monaco from 'monaco-editor/editor/editor.api.js';
import { createApp, h } from 'vue';
import CodeEditorWorkspace from '@/components/code-editor/CodeEditorWorkspace.vue';
import { languageSetupKey, type LanguageSetup } from '@/components/code-editor/workspace-language';
import type { CompileFeedback, EditorFiles } from '@/composables/useEditorBridge';
import { i18n } from '@/i18n';
import { applyAccent, defaultAccent } from '@/lib/accent';

type OpenPayload = {
  files: EditorFiles;
  entry: string;
  language: string;
  sdkTypes: string;
  sdkTypesUnavailable: boolean;
};

declare global {
  interface Window {
    monaco: typeof monaco;
    openWorkspace: (payload: OpenPayload) => void;
    savedFiles?: EditorFiles;
  }
}

const params = new URLSearchParams(location.search);
const noLanguageSetup: LanguageSetup = async () => ({ dispose: () => undefined });

document.documentElement.classList.toggle('light', params.get('theme') === 'light');
applyAccent(defaultAccent);

async function save(files: EditorFiles): Promise<CompileFeedback> {
  window.savedFiles = files;

  return { ok: true, message: 'Compiled' };
}

window.monaco = monaco;

window.openWorkspace = (payload) => {
  const app = createApp({ render: () => h(CodeEditorWorkspace, { ...payload, save }) });

  app.use(i18n);

  if (params.get('setup') === 'off') {
    app.provide(languageSetupKey, noLanguageSetup);
  }

  app.mount('#app');
};

document.body.dataset.ready = 'true';
