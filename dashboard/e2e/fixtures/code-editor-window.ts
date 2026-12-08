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
import { VueQueryPlugin } from '@tanstack/vue-query';
import * as monaco from 'monaco-editor/editor/editor.api.js';
import { createApp, defineComponent, h, ref, shallowRef } from 'vue';
import { createRouter, createWebHistory } from 'vue-router';
import { queryClient } from '@/api/queryClient';
import CodeEditorWindow from '@/components/code-editor/CodeEditorWindow.vue';
import type { EditorLibrary } from '@/components/code-editor/library-files';
import type { ConsoleEntry } from '@/components/code-editor/useEditorConsole';
import { languageSetupKey, type LanguageSetup } from '@/components/code-editor/workspace-language';
import { TooltipProvider } from '@/components/ui/tooltip';
import { useBackCloses } from '@/composables/useBackCloses';
import type {
  CompileFeedback,
  EditorFiles,
  EditorHistoryRunner,
  EditorOutcome,
  EditorWidget,
  PreviewActionRequest,
  PreviewActionResult,
  TestRunRequest,
  TestRunResult,
  TestTrigger,
  VersionsPage,
  VersionSummary,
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
  // With a key the window keeps unsaved code in the browser, as on the real pages.
  draftKey?: string;
  language?: string;
  libraries?: EditorLibrary[];
  // The SDK declarations the reference panel lists; none when left out.
  sdkTypes?: string;
  withTestRun?: boolean;
  testTriggers?: TestTrigger[];
  widget?: EditorWidget;
  fireSamples?: JsonObject;
  fireSamplesError?: string;
  eventSubscriptions?: string[];
  previewHost?: HostBehavior;
  // Hands the window a stand-in for the page's settings form: one button changes the settings to these values,
  // one saves them.
  settingsForm?: JsonObject;
  // The fake saved versions below; `canDelete: false` is a widget, whose versions the bot cannot delete.
  // `versions` sets how many are saved (3 when left out).
  history?: { canDelete: boolean; versions?: number };
  // Hands the window an upload that stores every image and sound at this link; without it the project takes none.
  mediaLink?: string;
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
    historyCalls: string[];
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

window.historyCalls = [];

// Three saved versions (or as many as asked), the newest live, two to a page; every save adds the next one on top.
let saved: VersionSummary[] = [];
let shownCount = 2;

function versionsPage(): EditorOutcome<VersionsPage> {
  const value = { versions: saved.slice(0, shownCount), hasMore: shownCount < saved.length };

  return { ok: true, value };
}

function fakeHistory(canDelete: boolean, count = 3): EditorHistoryRunner {
  saved = Array.from({ length: count }, (_, index) =>
    count - index).map((version) => ({
    id: `v${version}`,
    version,
    validationStatus: 'Valid',
    isCurrent: version === count,
  }));

  shownCount = 2;

  const runner: EditorHistoryRunner = {
    refresh: async () => {
      window.historyCalls.push('refresh');

      const next = saved.length + 1;

      saved = [{
        id: `v${next}`,
        version: next,
        validationStatus: 'Valid',
        isCurrent: true,
      },
      ...saved.map((entry) => ({ ...entry, isCurrent: false }))];

      shownCount = 2;

      return versionsPage();
    },
    loadMore: async () => {
      window.historyCalls.push('loadMore');
      shownCount += 2;

      return versionsPage();
    },
    rollback: async (versionId) => {
      window.historyCalls.push(`rollback ${versionId}`);
      saved = saved.map((entry) => ({ ...entry, isCurrent: entry.id === versionId }));

      return versionsPage();
    },
  };

  return canDelete
    ? {
        ...runner,
        remove: async (versionId) => {
          window.historyCalls.push(`remove ${versionId}`);
          saved = saved.filter((entry) => entry.id !== versionId);

          return versionsPage();
        },
      }
    : runner;
}

const editorWindow = shallowRef<InstanceType<typeof CodeEditorWindow>>();

window.editorLog = (entry) => editorWindow.value?.log(entry);
window.editorFire = (type, data) => editorWindow.value?.fire(type, data);

type PreviewSettings = (values: JsonObject, edited: boolean) => void;

function settingsSlot(values: JsonObject | undefined) {
  if (!values)
    return {};

  return {
    settings: ({ preview }: { preview: PreviewSettings }) => [
      h('button', { id: 'change-settings', onClick: () => preview(values, true) }, 'Change'),
      h('button', { id: 'save-settings', onClick: () => preview(values, false) }, 'Save'),
    ],
  };
}

const Host = defineComponent(() => {
  useBackCloses();

  const payload = shallowRef<WindowPayload>();
  const open = ref<boolean>(false);

  window.prepareWindow = (next) => {
    payload.value = next;
  };

  async function uploadMedia(): Promise<string> {
    return payload.value?.mediaLink ?? '';
  }

  function close(): void {
    window.closes += 1;
    open.value = false;
  }

  const history = shallowRef<EditorHistoryRunner>();

  function show(): void {
    const wanted = payload.value?.history;

    history.value = wanted
      ? fakeHistory(wanted.canDelete, wanted.versions)
      : undefined;

    open.value = true;
  }

  // The app frame mounts the one TooltipProvider the editor's icon actions use; this page stands in for it.
  return () => h(TooltipProvider, null, () => [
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
          draftKey: payload.value.draftKey,
          language: payload.value.language,
          libraries: payload.value.libraries,
          sdkTypes: payload.value.sdkTypes,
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
          uploadMedia: payload.value.mediaLink
            ? uploadMedia
            : undefined,
          ...(history.value
            ? {
                history: history.value,
                initialHistory: { versions: saved.slice(0, 2), hasMore: true },
              }
            : {}),
          save,
          onClose: close,
        }, settingsSlot(payload.value.settingsForm))
      : null,
  ]);
});

const router = createRouter({
  history: createWebHistory(),
  routes: [{ path: '/:any(.*)*', component: { render: () => null } }],
});

const app = createApp(Host);

app.use(VueQueryPlugin, { queryClient });
app.use(i18n);
app.use(router);
app.provide(languageSetupKey, noLanguageSetup);
await router.isReady();
app.mount('#app');

document.body.dataset.ready = 'true';
