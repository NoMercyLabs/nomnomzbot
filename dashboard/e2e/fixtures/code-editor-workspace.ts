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
import { VueQueryPlugin } from '@tanstack/vue-query';
import * as monaco from 'monaco-editor/editor/editor.api.js';
import { createApp, h } from 'vue';
import { queryClient } from '@/api/queryClient';
import CodeEditorWorkspace from '@/components/code-editor/CodeEditorWorkspace.vue';
import type { EditorLibrary } from '@/components/code-editor/library-files';
import { languageSetupKey, type LanguageSetup } from '@/components/code-editor/workspace-language';
import { TooltipProvider } from '@/components/ui/tooltip';
import type { EditorFiles } from '@/composables/useEditorBridge';
import { i18n } from '@/i18n';
import { applyAccent, defaultAccent } from '@/lib/accent';

type OpenPayload = {
  files: EditorFiles;
  entry: string;
  language: string;
  sdkTypes: string;
  sdkTypesUnavailable: boolean;
  libraries?: EditorLibrary[];
};

declare global {
  interface Window {
    monaco: typeof monaco;
    openWorkspace: (payload: OpenPayload) => void;
  }
}

const params = new URLSearchParams(location.search);
const noLanguageSetup: LanguageSetup = async () => ({ dispose: () => undefined });

document.documentElement.classList.toggle('light', params.get('theme') === 'light');
applyAccent(defaultAccent);

window.monaco = monaco;

window.openWorkspace = (payload) => {
  // The app frame mounts the one TooltipProvider the file list's icon actions use; this page stands in for it.
  const app = createApp({ render: () => h(TooltipProvider, null, () =>
    h(CodeEditorWorkspace, payload)) });

  app.use(VueQueryPlugin, { queryClient });
  app.use(i18n);

  if (params.get('setup') === 'off') {
    app.provide(languageSetupKey, noLanguageSetup);
  }

  app.mount('#app');
};

document.body.dataset.ready = 'true';
