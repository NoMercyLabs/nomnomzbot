<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The scenes that put back their own sound delay for one OBS input: save the delay of now for the live scene,
// and forget a saved one. Forgetting asks nothing first, because Undo saves the same delay again.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useObsState } from '@/api/obs';
import {
  useObsForgetSceneSoundDelay,
  useObsSaveSceneSoundDelay,
  useObsSceneSoundDelays,
  type ObsSceneSoundDelay,
} from '@/api/obsSceneSoundDelays';
import IconAction from '@/components/layout/IconAction.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useUndoOffer } from '@/composables/useUndoOffer';
import Trash from '~icons/nnz/trash';

import { toastObsError } from '../obsToast';

const props = defineProps<{ inputName: string; delayMs: number }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();

// The mixer shows this only while the OBS link is switched on.
const state = useObsState(channelId, true);
const delays = useObsSceneSoundDelays(channelId);
const saveDelay = useObsSaveSceneSoundDelay(channelId);
const forgetDelay = useObsForgetSceneSoundDelay(channelId);
const { offer, withdraw } = useUndoOffer(channelId);

const liveScene = computed(() => state.data.value?.currentScene ?? null);

const saveOff = computed(() =>
  liveScene.value === null
    ? t('dashboard.obs.audio.delay.scenes.noScene')
    : undefined);

const saved = computed(() =>
  (delays.data.value ?? [])
    .filter((delay) => delay.inputName === props.inputName)
    .sort((first, second) => first.sceneName.localeCompare(second.sceneName)));

function undoAbout(sceneName: string): string {
  return `obs-scene-sound-delay:${sceneName}:${props.inputName}`;
}

function save(): void {
  const sceneName = liveScene.value;

  if (sceneName === null) return;

  // A new save is the newer choice, so the Undo of an older forget goes away.
  withdraw(undoAbout(sceneName));

  saveDelay.mutate({
    sceneName,
    inputName: props.inputName,
    syncOffsetMs: props.delayMs,
  }, { onError: toastObsError });
}

function putBack(delay: ObsSceneSoundDelay): void {
  // The Undo can outlive this box, and only the promise still reports a refusal then.
  saveDelay.mutateAsync(delay).catch(toastObsError);
}

function forget(delay: ObsSceneSoundDelay): void {
  forgetDelay.mutate(delay, {
    onError: toastObsError,
    onSuccess: () => offer({
      about: undoAbout(delay.sceneName),
      message: t('dashboard.obs.audio.delay.scenes.forgotten', { scene: delay.sceneName }),
      undo: () => putBack(delay),
    }),
  });
}
</script>

<template>
  <div class="flex flex-col gap-2">
    <Button
      variant="outline"
      class="w-full max-md:[--button-height:44px]!"
      data-obs-delay-save
      :loading="saveDelay.isPending.value"
      :disabled-reason="saveOff"
      @click="save"
    >
      <span class="min-w-0 truncate" :title="liveScene ?? undefined">
        {{ liveScene === null
          ? $t('dashboard.obs.audio.delay.scenes.saveLive')
          : $t('dashboard.obs.audio.delay.scenes.save', { scene: liveScene }) }}
      </span>
    </Button>
    <p class="text-sm text-muted-foreground">
      {{ $t('dashboard.obs.audio.delay.scenes.help') }}
    </p>
    <InlineNotice
      v-if="delays.isError.value"
      tone="error"
      compact
      :error="delays.error.value"
      :on-retry="() => void delays.refetch()"
    >
      {{ $t('dashboard.obs.audio.delay.scenes.loadError') }}
    </InlineNotice>
    <ul
      v-else-if="saved.length > 0"
      class="flex flex-col md:max-h-40 md:overflow-y-auto"
      :aria-label="$t('dashboard.obs.audio.delay.scenes.list')"
    >
      <li
        v-for="delay in saved"
        :key="delay.sceneName"
        class="flex items-center gap-2"
        :data-obs-scene-delay="delay.sceneName"
      >
        <span class="min-w-0 flex-1 truncate text-sm" :title="delay.sceneName">
          {{ delay.sceneName }}
        </span>
        <span class="shrink-0 text-sm tabular-nums text-muted-foreground">
          {{ $t('dashboard.obs.audio.delay.value', { value: delay.syncOffsetMs }) }}
        </span>
        <IconAction
          class="[--button-icon:20px]! max-md:[--button-height:44px]!"
          data-obs-delay-forget
          :label="$t('dashboard.obs.audio.delay.scenes.forget', { scene: delay.sceneName })"
          @click="forget(delay)"
        >
          <Trash class="size-5" aria-hidden="true" />
        </IconAction>
      </li>
    </ul>
  </div>
</template>
