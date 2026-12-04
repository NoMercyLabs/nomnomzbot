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

// Test-only page for e2e/code-editor-window.spec.ts: the editor window without the API, opened by a button the
// way a page opens it, with the dashboard's back-button handling. `?theme=light` switches the theme.
import '@/styles/main.css';
import * as monaco from 'monaco-editor/editor/editor.api.js';
import { createApp, defineComponent, h, ref, shallowRef } from 'vue';
import { createRouter, createWebHistory } from 'vue-router';
import CodeEditorWindow from '@/components/code-editor/CodeEditorWindow.vue';
import { languageSetupKey, type LanguageSetup } from '@/components/code-editor/workspace-language';
import { useBackCloses } from '@/composables/useBackCloses';
import type { CompileFeedback, EditorFiles } from '@/composables/useEditorBridge';
import { i18n } from '@/i18n';
import { applyAccent, defaultAccent } from '@/lib/accent';

type WindowPayload = {
  title: string;
  files: EditorFiles;
  entry: string;
};

declare global {
  interface Window {
    monaco: typeof monaco;
    prepareWindow: (payload: WindowPayload) => void;
    nextFeedback: CompileFeedback;
    savedFiles: EditorFiles[];
    closes: number;
  }
}

const params = new URLSearchParams(location.search);
// The build markers and the close flow need no type checking; leaving it out keeps its markers out of the way.
const noLanguageSetup: LanguageSetup = async () => ({ dispose: () => undefined });

document.documentElement.classList.toggle('light', params.get('theme') === 'light');
applyAccent(defaultAccent);

window.monaco = monaco;
window.nextFeedback = { ok: true, message: 'Compiled' };
window.savedFiles = [];
window.closes = 0;

async function save(files: EditorFiles): Promise<CompileFeedback> {
  window.savedFiles.push(files);

  return window.nextFeedback;
}

const Host = defineComponent(() => {
  useBackCloses();

  const payload = shallowRef<WindowPayload>();
  const open = ref<boolean>(false);

  window.prepareWindow = (next) => {
    payload.value = next;
  };

  function close(): void {
    window.closes += 1;
    open.value = false;
  }

  function show(): void {
    open.value = true;
  }

  return () => [
    h('button', {
      id: 'opener',
      type: 'button',
      onClick: show,
    }, 'Open editor'),
    open.value && payload.value
      ? h(CodeEditorWindow, {
          ...payload.value,
          save,
          onClose: close,
        })
      : null,
  ];
});

const router = createRouter({
  history: createWebHistory(),
  routes: [{ path: '/:any(.*)*', component: { render: () => null } }],
});

const app = createApp(Host);

app.use(i18n);
app.use(router);
app.provide(languageSetupKey, noLanguageSetup);
await router.isReady();
app.mount('#app');

document.body.dataset.ready = 'true';
