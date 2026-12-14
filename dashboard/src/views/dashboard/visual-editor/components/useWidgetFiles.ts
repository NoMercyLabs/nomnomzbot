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

// The picked widget's files for Code mode: the file panel lists them and the code view shows the one picked there.
// A newly picked widget opens on its entry file, the file the bot starts it from.
import { useQuery } from '@tanstack/vue-query';
import { computed, ref, watch, type Ref } from 'vue';

import { fetchWidgetProject, type WidgetProject } from '@/api/widgetCode';
import type { Widget } from '@/api/widgets';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

export function useWidgetFiles(widget: Ref<Widget | null>) {
  const { channelId } = useCurrentChannel();

  const project = useQuery({
    queryKey: computed(() => ['channels', channelId.value, 'widgets', widget.value?.id ?? null, 'project']),
    queryFn: (): Promise<WidgetProject> =>
      fetchWidgetProject(channelId.value as string, widget.value?.id as string),
    enabled: computed<boolean>(() => channelId.value !== null && widget.value !== null),
    retry: false,
  });

  const files = computed<Record<string, string>>(() => project.data.value?.files ?? {});
  const entry = computed<string>(() => project.data.value?.manifest.entry ?? '');
  const paths = computed<string[]>(() => Object.keys(files.value));
  const active = ref<string>('');
  const text = computed<string>(() => files.value[active.value] ?? '');

  watch(entry, (next: string) => {
    active.value = next;
  }, { immediate: true });

  function select(path: string): void {
    active.value = path;
  }

  return {
    project,
    paths,
    entry,
    active,
    text,
    select,
  };
}
