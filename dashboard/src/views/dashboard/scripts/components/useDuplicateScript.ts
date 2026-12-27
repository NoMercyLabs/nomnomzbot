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
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  codeScriptsKey,
  fetchScriptProject,
  saveScriptProject,
  useCreateCodeScript,
  useDeleteCodeScript,
  useSaveScriptSettings,
  type CodeScriptDetail,
  type ScriptProject,
} from '@/api/codeScripts';
import { toastSuccess } from '@/composables/useActionToast';
import { errorText } from '@/lib/errors';
import type { JsonObject } from '@/lib/json';

import { isLibrary } from './scriptKind';
import { withoutSecrets } from './secretSettings';
import { LIBRARY_STARTER_SOURCE, STARTER_SOURCE } from './starterSource';

export type Duplicated = { ok: true; id: string } | { ok: false; message: string };

// A copy is the whole project and the saved values, except secrets. The bot creates a script from
// one file only, so the copy starts from the starter code and the project is saved over it.
export function useDuplicateScript() {
  const create = useCreateCodeScript();
  const saveSettings = useSaveScriptSettings();
  const remove = useDeleteCodeScript();
  const queries = useQueryClient();
  const { t } = useI18n();
  const pending = ref(false);

  // Null when the copy holds everything, else the reason it does not.
  async function fill(id: string, project: ScriptProject, values: JsonObject) {
    try {
      const saved = await saveScriptProject(id, project);

      if (!saved.ok)
        return saved.message;

      if (Object.keys(values).length > 0) {
        await saveSettings.mutateAsync({ id, values });
      }

      return null;
    } catch (failure) {
      return errorText(failure, t);
    }
  }

  // A copy that cannot be filled is removed, so no half made script stays behind.
  async function copy(script: CodeScriptDetail, name: string): Promise<Duplicated> {
    const project = await fetchScriptProject(script.id);

    if (!project)
      return { ok: false, message: t('dashboard.scripts.detail.notFound') };

    const id = await create.mutateAsync({
      name,
      description: script.description,
      kind: script.kind,
      sourceCode: isLibrary(script)
        ? LIBRARY_STARTER_SOURCE
        : STARTER_SOURCE,
    });

    if (id === null)
      return { ok: false, message: t('dashboard.scripts.detail.copyFailed') };

    const settings = withoutSecrets((script.settingsValues ?? {}) as JsonObject);
    const refused = await fill(id, project, settings.values);

    if (refused !== null) {
      await remove.mutateAsync(id);

      return { ok: false, message: refused };
    }

    if (settings.omitted.length > 0) {
      const names = settings.omitted.join(', ');

      toastSuccess(t('dashboard.scripts.detail.copyWithoutSecrets', { names }));
    }

    await queries.invalidateQueries({ queryKey: codeScriptsKey });

    return { ok: true, id };
  }

  async function duplicate(script: CodeScriptDetail, name: string): Promise<Duplicated> {
    pending.value = true;

    try {
      return await copy(script, name);
    } catch (failure) {
      return { ok: false, message: errorText(failure, t) };
    } finally {
      pending.value = false;
    }
  }

  return { duplicate, pending };
}
