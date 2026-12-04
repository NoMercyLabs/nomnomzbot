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

// Test-only page for e2e/code-editor-window.spec.ts, e2e/code-editor-test-run.spec.ts and
// e2e/code-editor-preview.spec.ts: the editor window without the API (a fake test run and a fake preview action
// host stand in for it), opened by a button the
// way a page opens it, with the dashboard's back-button handling. `?theme=light` switches the theme.
import '@/styles/main.css';
import * as monaco from 'monaco-editor/editor/editor.api.js';
import { createApp, defineComponent, h, ref, shallowRef } from 'vue';
import { createRouter, createWebHistory } from 'vue-router';
import CodeEditorWindow from '@/components/code-editor/CodeEditorWindow.vue';
import type { ConsoleEntry } from '@/components/code-editor/useEditorConsole';
import { languageSetupKey, type LanguageSetup } from '@/components/code-editor/workspace-language';
import { useBackCloses } from '@/composables/useBackCloses';
import type {
  CompileFeedback,
  EditorFiles,
  EditorOpenPayload,
  EditorOutcome,
  PreviewActionRequest,
  PreviewActionResult,
  TestRunRequest,
  TestRunResult,
  TestTrigger,
} from '@/composables/useEditorBridge';
import { i18n } from '@/i18n';
import type { JsonObject, JsonValue } from '@/lib/json';
import { applyAccent, defaultAccent } from '@/lib/accent';

// How the fake host answers the widget preview's speech call: a clip, the not-configured error, or nothing.
type HostBehavior = 'success' | 'error' | 'silent';

// `withTestRun` hands the window the fake test run below, the way a script page hands it the real one.
// `previewHost` hands it the fake preview action host below, the way a widget page hands it the real one.
type WindowPayload = {
  title: string;
  files: EditorFiles;
  entry: string;
  language?: string;
  withTestRun?: boolean;
  testTriggers?: TestTrigger[];
  widget?: EditorOpenPayload['widget'];
  fireSamples?: JsonObject;
  fireSamplesError?: string;
  eventSubscriptions?: string[];
  previewHost?: HostBehavior;
};

declare global {
  interface Window {
    monaco: typeof monaco;
    prepareWindow: (payload: WindowPayload) => void;
    nextFeedback: CompileFeedback;
    savedFiles: EditorFiles[];
    closes: number;
    nextRun: EditorOutcome<TestRunResult>;
    testRuns: TestRunRequest[];
    editorLog: (entry: ConsoleEntry) => void;
    editorFire: (type: string, data: JsonValue) => void;
    previewActions: PreviewActionRequest[];
  }
}

// A made-up clip: the widget alone plays it, and the test browser is muted.
const CLIP_URL = 'data:audio/wav;base64,UklGRg==';

const HOST_REPLIES = {
  success: {
    success: true,
    output: null,
    error: null,
    errorCode: null,
    variables: { 'tts.audioUrl': CLIP_URL },
  },
  error: {
    success: false,
    output: null,
    error: 'TTS is not configured.',
    errorCode: 'TTS_NOT_CONFIGURED',
    variables: {},
  },
} as const satisfies Record<Exclude<HostBehavior, 'silent'>, PreviewActionResult>;

const params = new URLSearchParams(location.search);
// The build markers and the close flow need no type checking; leaving it out keeps its markers out of the way.
const noLanguageSetup: LanguageSetup = async () => ({ dispose: () => undefined });

document.documentElement.classList.toggle('light', params.get('theme') === 'light');
applyAccent(defaultAccent);

window.monaco = monaco;
window.nextFeedback = { ok: true, message: 'Compiled' };
window.savedFiles = [];
window.closes = 0;

window.testRuns = [];

window.nextRun = {
  ok: true,
  value: {
    success: true,
    durationMs: 4,
    hostCallCount: 1,
    error: null,
    chatOutput: ['hello chat'],
    variablesSet: {},
    timeline: [],
    console: [],
    effects: [],
  },
};

async function save(files: EditorFiles): Promise<CompileFeedback> {
  window.savedFiles.push(files);

  return window.nextFeedback;
}

async function testRun(request: TestRunRequest): Promise<EditorOutcome<TestRunResult>> {
  window.testRuns.push(request);

  return window.nextRun;
}

window.previewActions = [];

// A silent host never answers, so the preview's own timeout has to end the call.
function previewHost(behavior: HostBehavior) {
  return (request: PreviewActionRequest): Promise<PreviewActionResult> => {
    window.previewActions.push(request);

    return behavior === 'silent'
      ? new Promise<PreviewActionResult>(() => undefined)
      : Promise.resolve(HOST_REPLIES[behavior]);
  };
}

const editorWindow = shallowRef<InstanceType<typeof CodeEditorWindow>>();

window.editorLog = (entry) => editorWindow.value?.log(entry);
window.editorFire = (type, data) => editorWindow.value?.fire(type, data);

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
          ref: editorWindow,
          title: payload.value.title,
          files: payload.value.files,
          entry: payload.value.entry,
          language: payload.value.language,
          testTriggers: payload.value.testTriggers,
          testRun: payload.value.withTestRun
            ? testRun
            : undefined,
          widget: payload.value.widget,
          fireSamples: payload.value.fireSamples,
          fireSamplesError: payload.value.fireSamplesError,
          eventSubscriptions: payload.value.eventSubscriptions,
          previewAction: payload.value.previewHost
            ? previewHost(payload.value.previewHost)
            : undefined,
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
