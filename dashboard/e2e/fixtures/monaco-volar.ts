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

// Test-only page for e2e/monaco-volar.spec.ts. Query switches, used to prove each assertion
// fails before the fix: `?volar=off` skips the language registration, `?collapse=1` gives the
// editor box no height.
import * as monaco from 'monaco-editor/editor/editor.api.js';
import { registerVueLanguage } from '@/components/code-editor/monaco/register-vue-language';

const SOURCE = `<script setup lang="ts">

</script>

<template>
  <div>text</div>
</template>
`;

const DECLARATIONS = {
  '/nnz.d.ts': 'declare const NomNomz: { chat: { send(text: string): Promise<void> } };\n',
} as const satisfies Record<string, string>;

declare global {
  interface Window {
    proof: {
      editor: monaco.editor.IStandaloneCodeEditor;
      model: monaco.editor.ITextModel;
      getMarkers(): monaco.editor.IMarker[];
    };
  }
}

const params = new URLSearchParams(location.search);
const container = document.getElementById('editor');

if (!container) {
  throw new Error('missing #editor');
}

container.classList.toggle('collapsed', params.has('collapse'));

if (params.get('volar') !== 'off') {
  await registerVueLanguage(DECLARATIONS);
} else {
  monaco.languages.register({ id: 'vue', extensions: ['.vue'] });
  monaco.editor.createModel(DECLARATIONS['/nnz.d.ts'], 'typescript', monaco.Uri.file('/nnz.d.ts'));
}

const model = monaco.editor.createModel(SOURCE, 'vue', monaco.Uri.parse('file:///src/App.vue'));
const editor = monaco.editor.create(container, {
  model,
  automaticLayout: true,
  fixedOverflowWidgets: true,
});

window.proof = {
  editor,
  model,
  getMarkers: () => monaco.editor.getModelMarkers({ resource: model.uri }),
};

container.dataset.ready = 'true';
