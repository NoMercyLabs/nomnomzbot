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

import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { ApiError } from '@/api/errors';
import { usePipelineCatalog } from '@/api/pipelines';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState, type PanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';
import { useStepGroups } from '@/views/dashboard/pipelines/components/useStepGroups';

// The steps a key without a list can start by name (StreamDeckActions on the server).
const START_FAMILIES = ['music_', 'obs_'] as const satisfies string[];

// Every step of the bot in its groups, and whether they are on screen yet.
export function useKeySteps() {
  const { channelId } = useCurrentChannel();
  const catalog = usePipelineCatalog(channelId);
  const actions = computed(() => catalog.data.value?.actions ?? []);
  const { groups, wordsReady } = useStepGroups(actions);
  const loaded = usePanelState(catalog, () =>
    actions.value.length === 0);

  const state = computed<PanelState>(() =>
    loaded.value === 'ready' && !wordsReady.value
      ? 'loading'
      : loaded.value);

  return {
    actions,
    groups,
    state,
    error: catalog.error,
    refetch: catalog.refetch,
  } as const;
}

// The steps picked for one key. Until the person changes something these are the saved ones; without a saved
// list they are music and OBS.
export function useStepPicks(saved: () => string[] | null) {
  const { t } = useI18n();
  const { actions, state } = useKeySteps();
  const changed = ref<string[] | null>(null);

  const startSteps = computed(() =>
    actions.value
      .map((action) => action.type)
      .filter((type) => START_FAMILIES.some((family) => type.startsWith(family))));

  const picks = computed<string[]>({
    get: () => changed.value ?? saved() ?? startSteps.value,
    set: (next) => {
      changed.value = next;
    },
  });

  // Why nothing can be sent yet: a list the person has not seen is never sent.
  const waitReason = computed<string | undefined>(() => {
    if (state.value === 'loading')
      return t('common.off.waitForData');

    return state.value === 'error'
      ? t('dashboard.settings.apiDevices.steps.notLoaded')
      : undefined;
  });

  function reset(): void {
    changed.value = null;
  }

  return {
    picks,
    waitReason,
    reset,
  } as const;
}

// What the bot said no to: a refusal that names a picked step belongs next to the picker, the rest to the form.
export function useKeyRefusal() {
  const { t } = useI18n();
  const formError = ref<string | undefined>(undefined);
  const stepsError = ref<string | undefined>(undefined);

  function clear(): void {
    formError.value = undefined;
    stepsError.value = undefined;
  }

  function show(failure: Error, steps: string[] | null, words = errorText(failure, t)): void {
    clear();

    const reason = failure instanceof ApiError
      ? failure.detail ?? ''
      : '';
    const target = steps?.some((step) => reason.includes(`'${step}'`)) === true
      ? stepsError
      : formError;

    target.value = words;
  }

  return {
    formError,
    stepsError,
    clear,
    show,
  } as const;
}
