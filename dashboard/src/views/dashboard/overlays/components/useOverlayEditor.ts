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

import { useQueryClient } from '@tanstack/vue-query';
import { ref, type Ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  fetchWidgetBuild,
  fetchWidgetSdkTypes,
  fetchWidgetVersions,
  rollbackWidget,
  runWidgetPreviewAction,
  saveWidgetProject,
  type WidgetProject,
} from '@/api/widgetCode';
import { useUploadAsset } from '@/api/assets';
import { fetchScriptLibraries, type ScriptLibrary } from '@/api/codeScripts';
import {
  widgetProjectKey,
  currentWidgetProjectOptions,
  widgetSamplesOptions,
  widgetSchemaKey,
  widgetsKey,
  type Widget,
} from '@/api/widgets';
import type { UploadMedia } from '@/components/code-editor/useAddFiles';
import type {
  CompileFeedback,
  EditorFiles,
  EditorHistoryRunner,
  EditorOutcome,
  PreviewActionRequest,
  PreviewActionResult,
  VersionsPage,
  VersionSummary,
} from '@/composables/useEditorBridge';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { ensureWords } from '@/i18n';
import { merge } from '@/lib/array';
import { errorText } from '@/lib/errors';
import type { JsonObject } from '@/lib/json';

import { overlayWords } from '../words';

import { assetTitle, uniqueAssetName } from './assetLink';

export type OverlayEditorSession = {
  project: WidgetProject;
  sdkTypes: string | null;
  samples: JsonObject;
  samplesError: string | undefined;
  libraries: ScriptLibrary[];
  versions: VersionsPage;
};

export type OverlayEditor = {
  session: Ref<OverlayEditorSession | null>;
  opening: Ref<boolean>;
  failure: Ref<string | null>;
  open: () => Promise<void>;
  close: () => Promise<void>;
  save: (files: EditorFiles) => Promise<CompileFeedback>;
  previewAction: (request: PreviewActionRequest) => Promise<PreviewActionResult>;
  savedBuild: () => Promise<string>;
  uploadMedia: UploadMedia;
  history: EditorHistoryRunner;
};

// Everything the code editor asks of one overlay: its files, save and compile, the typed `NomNomz` declarations,
// the sample events and preview actions of its fire bar, and its saved versions (read, load more, roll back).
export function useOverlayEditor(widget: () => Widget) {
  void ensureWords(overlayWords);

  const { t } = useI18n();
  const { channelId } = useCurrentChannel();
  const queries = useQueryClient();
  const upload = useUploadAsset(channelId);

  const session = ref<OverlayEditorSession | null>(null);
  const opening = ref(false);
  const failure = ref<string | null>(null);

  // The versions the editor has been shown so far; its list is replaced by each page it is sent.
  let loaded: VersionSummary[] = [];
  let page = 1;
  let hasMore = false;

  function channel(): string {
    return channelId.value as string;
  }

  function shown() {
    return { versions: loaded, hasMore } as const satisfies VersionsPage;
  }

  async function open(): Promise<void> {
    const current = widget();

    opening.value = true;
    failure.value = null;

    try {
      const activeId = current.activeVersionId ?? null;
      const owner = channel();
      // Only a Vue widget has the build step that an `@lib/<slug>` import needs.
      const librariesRead = current.framework === 'vue'
        ? fetchScriptLibraries()
        : null;
      const projectRead = queries.query(currentWidgetProjectOptions(owner, current.id));
      // The reads do not depend on each other, so the editor waits for the slowest one only.
      const [first, project, sdkTypes, samples, libraries] = await Promise.all([
        fetchWidgetVersions(owner, current.id, activeId, 1),
        projectRead,
        fetchWidgetSdkTypes(current.id),
        samplesOf(),
        librariesRead,
      ]);

      loaded = first.versions;
      page = 1;
      hasMore = first.hasMore;

      session.value = {
        project,
        sdkTypes,
        samples: samples.table,
        samplesError: samples.error,
        libraries: libraries ?? [],
        versions: shown(),
      };
    } catch (error) {
      failure.value = errorText(error, t);
    } finally {
      opening.value = false;
    }
  }

  // A failed samples read still opens the editor; its fire bar then says so and fires nothing.
  async function samplesOf(): Promise<{ table: JsonObject; error: string | undefined }> {
    try {
      const options = widgetSamplesOptions(channel(), widget().id);
      const table = await queries.query(options);

      return { table, error: undefined };
    } catch (error) {
      return { table: {}, error: `${t('dashboard.overlays.editor.samplesFailed')} ${errorText(error, t)}` };
    }
  }

  async function close(): Promise<void> {
    session.value = null;
    await queries.invalidateQueries({ queryKey: widgetsKey(channelId.value) });
  }

  async function save(files: EditorFiles): Promise<CompileFeedback> {
    if (!session.value)
      return { ok: false, message: '' };

    const feedback = await saveWidgetProject(channel(), widget().id, {
      ...session.value.project,
      files,
    });

    if (!feedback.ok)
      return feedback;

    refreshForm();

    return { ok: true, message: t('dashboard.overlays.editor.compiled') };
  }

  // The code declares the settings form, so a new current version can have another form.
  // The saved source is shared with the canvas and the preview, so it is read again after a save or a roll back.
  function refreshForm(): void {
    void queries.invalidateQueries({ queryKey: widgetProjectKey(channelId.value, widget().id) });
    void queries.invalidateQueries({ queryKey: widgetSchemaKey(channelId.value, widget().id) });
  }

  function previewAction(request: PreviewActionRequest): Promise<PreviewActionResult> {
    return runWidgetPreviewAction(channel(), request);
  }

  // The preview's first frame runs the saved build, so opening the editor does not wait for the compiler.
  function savedBuild(): Promise<string> {
    return fetchWidgetBuild(channel(), widget().id);
  }

  async function uploadMedia(file: File): Promise<string> {
    const saved = await upload.mutateAsync({
      file,
      name: uniqueAssetName(file.name),
      displayName: assetTitle(file.name),
    });

    return saved.url;
  }

  async function guarded(run: () => Promise<void>): Promise<EditorOutcome<VersionsPage>> {
    try {
      await run();

      return { ok: true, value: shown() };
    } catch (error) {
      return { ok: false, message: errorText(error, t) };
    }
  }

  const history = {
    refresh: () =>
      guarded(async () => {
        const first = await fetchWidgetVersions(channel(), widget().id, currentVersionId(), 1);

        loaded = first.versions;
        page = 1;
        hasMore = first.hasMore;
      }),
    loadMore: () =>
      guarded(async () => {
        const id = widget().id;
        const next = await fetchWidgetVersions(channel(), id, currentVersionId(), page + 1);

        loaded = Array.from(merge(loaded, next.versions));
        page += 1;
        hasMore = next.hasMore;
      }),
    rollback: (versionId: string) =>
      guarded(async () => {
        await rollbackWidget(channel(), widget().id, versionId);
        refreshForm();

        loaded = loaded.map((entry) => ({
          ...entry,
          isCurrent: entry.id === versionId,
        }));
      }),
    // No remove: the bot has no way to delete a saved widget version.
  } as const satisfies EditorHistoryRunner;

  function currentVersionId(): string | null {
    return loaded.find((entry) => entry.isCurrent)?.id ?? null;
  }

  return {
    session,
    opening,
    failure,
    open,
    close,
    save,
    previewAction,
    savedBuild,
    uploadMedia,
    history,
  } as const satisfies OverlayEditor;
}
