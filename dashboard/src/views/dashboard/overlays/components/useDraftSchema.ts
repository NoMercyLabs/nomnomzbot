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
import { computed, ref, shallowRef, watch, type MaybeRefOrGetter, toValue } from 'vue';

import { ApiError } from '@/api/errors';
import { fetchDraftWidgetSchema, type WidgetProject } from '@/api/widgetCode';
import type { WidgetSettingsSchema } from '@/api/widgets';

// A bot from before this read answers one of these; the form then follows a save, as it did.
const NOT_OFFERED = [404, 405] as const satisfies readonly number[];

// Only these files can declare the form, so typing anywhere else asks the bot nothing.
function declares([path, content]: [string, string]): boolean {
  return path === 'settings.json' || content.includes('defineSettings');
}

/**
 * The settings form of the code as it is typed in the editor, before a save. Half-typed code keeps the last form
 * that could be read, and `problem` says what is wrong with it.
 */
export function useDraftSchema(
  channelId: MaybeRefOrGetter<string | null>,
  widgetId: MaybeRefOrGetter<string>,
  project: MaybeRefOrGetter<WidgetProject | undefined>,
) {
  const schema = shallowRef<WidgetSettingsSchema | null>(null);
  const problem = ref<string>('');
  const declaring = computed<string | null>(() => {
    const files = toValue(project)?.files;

    return files
      ? JSON.stringify(Object.entries(files).filter(declares))
      : null;
  });

  watch([declaring, () => toValue(widgetId)], async ([text, id], _before, onCleanup) => {
    const channel = toValue(channelId);
    const draft = toValue(project);
    let isLatest = true;

    onCleanup(() => {
      isLatest = false;
    });

    if (text === null || !draft || !channel) {
      schema.value = null;
      problem.value = '';

      return;
    }

    try {
      const answer = await fetchDraftWidgetSchema(channel, id, draft);

      if (!isLatest) return;

      schema.value = answer;
      problem.value = '';
    } catch (error) {
      if (!isLatest || !(error instanceof ApiError)) return;

      problem.value = NOT_OFFERED.includes(error.status ?? 0)
        ? ''
        : error.message;
    }
  }, { immediate: true });

  return { schema, problem };
}
