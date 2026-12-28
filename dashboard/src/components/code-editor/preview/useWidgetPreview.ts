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

// The live widget preview (server preview.js initPreview): it builds the files as edited, debounced, renders
// them in the sandboxed frame and reports what the widget does. This is a dev-loop aid only; Save & Compile
// on the server stays the build that counts.
import { useDebounceFn } from '@vueuse/core';
import { onMounted, ref, shallowRef, watch, type ShallowRef } from 'vue';
import { useI18n } from 'vue-i18n';
import type { EditorFiles, EditorWidget } from '@/composables/useEditorBridge';
import { planHtmlPage, renderHtmlPage } from '../../../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Html/html-page.js';
import { merge } from '@/lib/array';
import type { JsonObject, JsonValue } from '@/lib/json';
import { libraryFiles, type EditorLibrary } from '../library-files';
import { mediaLinks } from '../media-file';
import type { ConsoleEntry } from '../useEditorConsole';
import { bundleWidget, type Bundle, type Translate } from './bundler';
import { bundleDocument, htmlDocument, type FrameDocument, type FrameScripts } from './frame-document';
import { hostActionReply, runHostAction, type HostAction } from './host-action';
import type { LiveMusic } from './live-music';
import { loadOverlayTheme } from './overlay-theme';
import { buildError, runError, type PreviewError } from './preview-error';
import type { LogEntry, LogRow } from './preview-log';
import { loadPreviewSdk, type ConsoleMessage, type ErrorMessage, type HostActionMessage } from './preview-sdk';
import { formatFileLine, locateInStack, type RenderedLayout } from './stack-location';
import { fireableEvents, subscribedEvents } from './subscriptions';
import { loadEsbuild, loadVueRuntime, loadVueSfc, type EsbuildApi, type VueSfcApi } from './toolchain';
import { usePreviewMessages } from './usePreviewMessages';

export type PreviewMode = 'bundle' | 'html';

/** A label key over the pane, with the reason a load failed when there is one. */
export type PreviewNote = {
  key: string;
  values: Record<string, string>;
  detail: string;
  error: boolean;
};

export type WidgetPreviewOptions = {
  frame: Readonly<ShallowRef<HTMLIFrameElement | null>>;
  entry: string;
  language: string;
  snapshot: () => EditorFiles;
  libraries: readonly EditorLibrary[];
  widget: () => EditorWidget | undefined;
  fireSamples?: JsonObject;
  // The channel's real music now; the frame answers data reads with it and the fixture when it is empty.
  live?: () => LiveMusic;
  // The channel's master volume now, 0 while muted; undefined until the bot answered.
  channelVolume?: () => number | undefined;
  eventSubscriptions: readonly string[];
  // The widget's saved build from the bot. While the code is still as it opened, the frame runs this build as the
  // OBS source does, so the in-browser compiler loads only on the first edit, or when the build cannot be read.
  prebuilt?: () => Promise<string>;
  // Says the code differs from the saved version. The saved build never stands in for code opened that way.
  edited?: () => boolean;
  console: {
    add: (entry: ConsoleEntry) => void;
    clear: () => void;
  };
  previewAction?: HostAction;
};

const REBUILD_DEBOUNCE_MS = 500;
// The server's sample of a stream's numbers (every metric filled); the SDK answers data.streamStats with it.
const STREAM_STATS_SAMPLE = 'raid_recap.show';
const HTML_ENTRY = /\.html?$/i;

export function previewModeOf(language: string, entry: string): PreviewMode {
  return language.toLowerCase() !== 'vue' && HTML_ENTRY.test(entry)
    ? 'html'
    : 'bundle';
}

// A thrown value has no type to name; this guard is where it gets one.
function isError(failure: unknown): failure is Error {
  return failure instanceof Error;
}

export function useWidgetPreview(options: WidgetPreviewOptions) {
  const { t } = useI18n();
  const mode = previewModeOf(options.language, options.entry);
  const isVue = options.language.toLowerCase() === 'vue';
  const libraries = libraryFiles(options.libraries);

  const note = shallowRef<PreviewNote | null>({
    key: 'previewStarting',
    values: {},
    detail: '',
    error: false,
  });
  const srcdoc = ref<string>('');
  const error = shallowRef<PreviewError | null>(null);
  const log = shallowRef<readonly LogRow[]>([]);
  // What the running widget listens to; the fire bar lists these. Read from the code only until the widget first ran.
  const openedFiles = options.snapshot();
  const listened = subscribedEvents(openedFiles, options.eventSubscriptions);
  const events = shallowRef<readonly string[]>(listened);
  const openedCode = JSON.stringify(openedFiles);
  // The saved build stands in for saved code only, in bundle mode, until the first edit or a failed read.
  let savedBuild = mode === 'bundle' && options.edited?.() !== true
    ? options.prebuilt
    : undefined;

  let esbuild: EsbuildApi | null = null;
  let sfc: VueSfcApi | null = null;
  let sdk: string | null = null;
  let vueRuntime: string | null = null;
  let theme = '';
  // Null while the saved build runs: it has no source map, so its lines name no line of the author's files.
  let layout: RenderedLayout | null = null;
  let nextLogId = 0;
  let runs = 0;
  // A slow build that finishes after a newer one never replaces the newer result.
  let generation = 0;

  const translate: Translate = (key, values) => t(`codeEditor.labels.${key}`, values);

  function showNote(key: string, failed: boolean, detail = '', values: Record<string, string> = {}): void {
    note.value = {
      key,
      values,
      detail,
      error: failed,
    };
  }

  function addLog(entry: LogEntry): void {
    nextLogId += 1;
    log.value = [...log.value, { id: nextLogId, entry }];
  }

  // The settings the frame got last: a changed volume goes out with them, not with the ones it started on.
  let givenSettings: JsonObject | undefined;

  function currentSettings(): JsonObject {
    return givenSettings ?? options.widget()?.settings ?? {};
  }

  /** The bot adds the channel's volume to the settings of a widget that plays its own sounds. */
  function withChannelVolume(settings: JsonObject): JsonObject {
    const channelMasterVolume = options.channelVolume?.();

    return channelMasterVolume === undefined
      ? settings
      : { ...settings, channelMasterVolume };
  }

  function scripts(files: EditorFiles): FrameScripts {
    const widget = options.widget();

    return {
      globals: {
        WIDGET_PREVIEW_STATS: options.fireSamples?.[STREAM_STATS_SAMPLE] ?? null,
        WIDGET_PREVIEW_NOW_PLAYING: options.live?.().nowPlaying ?? null,
        WIDGET_PREVIEW_QUEUE: options.live?.().queue ?? null,
        WIDGET_ID: widget?.id ?? 'preview',
        WIDGET_TOKEN: 'preview',
        WIDGET_NAME: widget?.name ?? t('codeEditor.labels.previewWidgetName'),
        WIDGET_SETTINGS: withChannelVolume(widget?.settings ?? {}),
        WIDGET_EVENT_SUBSCRIPTIONS: subscribedEvents(files, options.eventSubscriptions),
        WIDGET_ASSETS: mediaLinks(files),
      },
      sdk: sdk ?? '',
      vueRuntime,
    };
  }

  function showFrame(document: FrameDocument, bundle: Bundle | null): void {
    log.value = [];
    options.console.clear();
    error.value = null;
    note.value = null;

    layout = {
      entry: options.entry,
      lineOffset: document.lineOffset,
      bundleMap: bundle?.bundleMap ?? null,
      vueMaps: bundle?.vueMaps ?? new Map(),
    };

    // Refresh on unchanged code gives the same document, and only a changed one restarts the widget.
    runs += 1;
    srcdoc.value = `${document.srcdoc}\n<!-- run ${runs} -->`;
  }

  async function ensureVueCompiler(): Promise<boolean> {
    if (!isVue || sfc)
      return true;

    showNote('previewLoadingVue', false);

    try {
      sfc = await loadVueSfc();

      return true;
    } catch (failure) {
      showNote('previewVueLoadFailed', true, isError(failure)
        ? failure.message
        : String(failure));

      return false;
    }
  }

  async function buildBundle(compiler: EsbuildApi): Promise<void> {
    const files = options.snapshot();

    if (!(options.entry in files)) {
      showNote('previewEntryMissing', true, '', { entry: options.entry });

      return;
    }

    if (!(await ensureVueCompiler())) return;

    generation += 1;
    const current = generation;

    try {
      const bundle = await bundleWidget({
        esbuild: compiler,
        sfc,
        files: { ...files, ...libraries },
        entry: options.entry,
        translate,
      });

      if (current !== generation) return;

      const frameScripts = scripts(files);
      const { javascript, css } = bundle;

      showFrame(bundleDocument(frameScripts, javascript, css, theme), bundle);
    } catch (failure) {
      if (current !== generation) return;

      const problem = isError(failure)
        ? failure
        : new Error(String(failure));

      showBuildError(problem);
    }
  }

  // The last good frame stays under the message, so a typo does not blank the widget.
  function showBuildError(problem: Error): void {
    note.value = null;
    error.value = buildError(problem);
  }

  // The compiler is only loaded for a page that imports project files.
  async function bundleModule(files: EditorFiles): Promise<string> {
    esbuild ??= await loadEsbuild();

    const bundle = await bundleWidget({
      esbuild,
      sfc: null,
      files,
      entry: options.entry,
      translate,
      html: true,
    });

    return bundle.javascript;
  }

  async function renderHtml(): Promise<void> {
    const files = options.snapshot();

    generation += 1;
    const current = generation;

    try {
      const bundles: string[] = [];

      for (const source of planHtmlPage(files, options.entry)) {
        bundles.push(await bundleModule({ ...files, [options.entry]: source }));
      }

      const page = renderHtmlPage(files, options.entry, bundles);

      if (current !== generation) return;

      const frameScripts = scripts(files);

      showFrame(htmlDocument(frameScripts, page), null);
    } catch (failure) {
      if (current !== generation) return;

      const problem = isError(failure)
        ? failure
        : new Error(String(failure));

      showBuildError(problem);
    }
  }

  // A build that cannot be read (never saved, or the bot refused) falls back to building the code here.
  async function runPrebuilt(read: () => Promise<string>): Promise<void> {
    generation += 1;
    const current = generation;

    try {
      const javascript = await read();

      if (current !== generation) return;

      const frameScripts = scripts(options.snapshot());

      showFrame(bundleDocument(frameScripts, javascript, '', theme), null);
      layout = null;
    } catch {
      if (current !== generation) return;

      savedBuild = undefined;
      void buildInBrowser();
    }
  }

  async function buildInBrowser(): Promise<void> {
    try {
      esbuild ??= await loadEsbuild();
    } catch (failure) {
      showNote('previewUnavailable', true, isError(failure)
        ? failure.message
        : String(failure));

      return;
    }

    await buildBundle(esbuild);
  }

  // The first edit retires the saved build for good: an undo back to the opened code still builds here.
  function codeAsOpened(): boolean {
    if (savedBuild !== undefined && JSON.stringify(options.snapshot()) !== openedCode) {
      savedBuild = undefined;
    }

    return savedBuild !== undefined;
  }

  function rebuildNow(): void {
    if (sdk === null) return;

    if (savedBuild !== undefined && codeAsOpened()) {
      void runPrebuilt(savedBuild);

      return;
    }

    if (mode === 'html') {
      void renderHtml();

      return;
    }

    void buildInBrowser();
  }

  const schedule = useDebounceFn(rebuildNow, REBUILD_DEBOUNCE_MS);

  function where(stack: string) {
    return layout && locateInStack(stack, layout, options.snapshot());
  }

  function showConsoleEntry(entry: ConsoleMessage): void {
    const source = where(entry.stack);

    options.console.add({
      level: entry.level,
      text: entry.text,
      where: formatFileLine(source),
      at: entry.at,
    });
  }

  function showRunError(entry: ErrorMessage): void {
    const message = entry.message || t('codeEditor.labels.previewLogError');

    error.value = runError(message, entry.stack, where(entry.stack));
  }

  const frameMessages = usePreviewMessages(options.frame, {
    console: showConsoleEntry,
    subscriptions: (reported) => {
      const known = Object.keys(options.fireSamples ?? {});

      events.value = fireableEvents(reported, merge(known, options.eventSubscriptions));
    },
    hostAction: async (entry: HostActionMessage) => {
      const result = await runHostAction(entry, options.previewAction);

      frameMessages.post(hostActionReply(entry.requestId, result));
    },
    log: addLog,
    error: showRunError,
  });

  /** Fires an event at the widget, as the overlay would deliver it. */
  function fire(type: string, data: JsonValue): void {
    addLog({ kind: 'fired', type });
    frameMessages.post({ __nnzFire: { type, data } });
  }

  /** Gives the running widget new settings, as the bot does after a save; the widget does not restart. */
  function applySettings(settings: JsonObject): void {
    givenSettings = settings;
    frameMessages.post({ __nnzSettings: withChannelVolume(settings) });
  }

  // A moved master volume or a mute reaches the running widget as it does on stream.
  if (options.channelVolume) {
    watch(options.channelVolume, () =>
      applySettings(currentSettings()));
  }

  // A song change reaches the running widget's next read; the widget itself does not restart.
  if (options.live) {
    watch(options.live, (music) => {
      frameMessages.post({ __nnzLive: music });
    });
  }

  async function start(): Promise<void> {
    try {
      const [loadedSdk, loadedTheme, compiler, runtime] = await Promise.all([
        loadPreviewSdk(),
        loadOverlayTheme(),
        mode === 'bundle' && savedBuild === undefined
          ? loadEsbuild()
          : null,
        isVue
          ? loadVueRuntime()
          : null,
      ]);

      sdk = loadedSdk;
      theme = loadedTheme;
      esbuild = compiler;
      vueRuntime = runtime;
      rebuildNow();
    } catch (failure) {
      showNote('previewUnavailable', true, isError(failure)
        ? failure.message
        : String(failure));
    }
  }

  /** The Refresh button: runs the widget again, or tries the start again when that failed. */
  function refresh(): void {
    if (sdk === null && note.value?.error) {
      void start();

      return;
    }

    rebuildNow();
  }

  onMounted(() => {
    void start();
  });

  return {
    mode,
    note,
    srcdoc,
    error,
    log,
    events,
    schedule,
    refresh,
    fire,
    applySettings,
  } as const;
}

export type WidgetPreview = ReturnType<typeof useWidgetPreview>;
