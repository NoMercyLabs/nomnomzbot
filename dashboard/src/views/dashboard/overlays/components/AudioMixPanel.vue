<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel's master and TTS volume. Each row has a slider and a number box; both commit on release,
// blur or Enter, and one write carries both volumes. The default and the limits come from the server.
import { computed, reactive, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { audioMixRefusals, useAudioMix, useSaveAudioMix, type AudioMixChange } from '@/api/audioMix';
import { ApiError } from '@/api/errors';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Slider } from '@/components/ui/slider';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { PanelState } from '@/composables/usePanelState';
import { lookup } from '@/lib/array';
import { errorText } from '@/lib/errors';
import ActionRow from '@/components/layout/ActionRow.vue';
import Muted from '~icons/nnz/volume-muted';
import Loud from '~icons/nnz/volume-two';

type Field = Exclude<keyof AudioMixChange, 'isMuted'>;

// In the drawer the sheet frames the panel, so it drops its own border.
defineProps<{ flush?: boolean }>();

const fields = [
  { field: 'masterVolume', text: 'master' },
  { field: 'ttsVolume', text: 'tts' },
  { field: 'musicDuckPercent', text: 'musicDuck' },
] as const satisfies readonly { field: Field; text: string }[];

// Ducking is a share of the music volume, so it always runs 0 to 100 whatever limits the volumes have.
const duckLowest = 0;
const duckHighest = 100;

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const mix = useAudioMix(channelId);
const save = useSaveAudioMix(channelId);
// Which control sent the running save, so only that button shows that it is busy.
const sent = ref<'mute' | 'volume' | 'reset'>('volume');

const stored = computed(() => mix.data.value ?? null);
const writable = computed(() => can('sounds:write'));
// A server that predates ducking sends no percent, so the row stays hidden instead of showing a made-up number.
const ducks = computed(() => stored.value?.musicDuckPercent !== undefined);
const rows = computed(() => fields.filter((row) => row.field !== 'musicDuckPercent' || ducks.value));
const draft = reactive<Record<Field, number>>({
  masterVolume: 0,
  ttsVolume: 0,
  musicDuckPercent: 0,
});

const volumeLowest = computed(() => Number(stored.value?.minVolume ?? 0));
const volumeHighest = computed(() => Number(stored.value?.maxVolume ?? 100));

function lowestOf(field: Field): number {
  return field === 'musicDuckPercent'
    ? duckLowest
    : volumeLowest.value;
}

function highestOf(field: Field): number {
  return field === 'musicDuckPercent'
    ? duckHighest
    : volumeHighest.value;
}

const state = computed<PanelState>(() => {
  if (mix.isError.value)
    return 'error';

  return mix.isPending.value
    ? 'loading'
    : 'ready';
});

// The saved numbers are what the draft shows again after a refusal.
function showStored(): void {
  draft.masterVolume = Number(stored.value?.masterVolume ?? 0);
  draft.ttsVolume = Number(stored.value?.ttsVolume ?? 0);
  draft.musicDuckPercent = Number(stored.value?.musicDuckPercent ?? 0);
}

watch(stored, showStored, { immediate: true });

function defaultOf(field: Field): number {
  const standards = {
    masterVolume: stored.value?.defaultMasterVolume,
    ttsVolume: stored.value?.defaultTtsVolume,
    musicDuckPercent: stored.value?.defaultMusicDuckPercent,
  } as const satisfies Record<Field, number | string | undefined>;

  return Number(standards[field]);
}

const muted = computed(() => stored.value?.isMuted === true);

function hintOf(field: Field): string {
  if (!stored.value)
    return '';

  return muted.value && field === 'masterVolume'
    ? t('dashboard.overlays.audioMix.mutedHint', { value: Number(stored.value.masterVolume) })
    : t('dashboard.overlays.audioMix.defaultHint', { value: defaultOf(field) });
}

// The mute goes out with the saved volumes, so the bot keeps them and plays them again after an unmute.
function toggleMute(): void {
  const current = stored.value;

  if (!current) return;

  const change = {
    masterVolume: Number(current.masterVolume),
    ttsVolume: Number(current.ttsVolume),
    isMuted: !muted.value,
  } as const satisfies AudioMixChange;

  sent.value = 'mute';
  save.mutate(change);
}

function clamp(field: Field, raw: number): number {
  const whole = Math.trunc(raw);
  const floor = lowestOf(field);
  const ceiling = highestOf(field);

  return Number.isFinite(whole)
    ? Math.min(ceiling, Math.max(floor, whole))
    : floor;
}

function commit(field: Field): void {
  const current = stored.value;

  if (!current) return;

  draft[field] = clamp(field, draft[field]);

  if (draft[field] === Number(current[field])) return;

  const change = {
    masterVolume: Number(current.masterVolume),
    ttsVolume: Number(current.ttsVolume),
    musicDuckPercent: ducks.value
      ? Number(current.musicDuckPercent)
      : undefined,
    [field]: draft[field],
  } as const satisfies AudioMixChange;

  sent.value = 'volume';
  save.mutate(change, { onError: showStored });
}

const atDefaults = computed(() =>
  rows.value.every((row) => Number(stored.value?.[row.field]) === defaultOf(row.field)));

// One write returns every shown volume to the platform default the server sent.
function resetToDefaults(): void {
  if (!stored.value) return;

  const change = {
    masterVolume: defaultOf('masterVolume'),
    ttsVolume: defaultOf('ttsVolume'),
    musicDuckPercent: ducks.value
      ? defaultOf('musicDuckPercent')
      : undefined,
  } as const satisfies AudioMixChange;

  sent.value = 'reset';
  save.mutate(change, { onError: showStored });
}

function slide(field: Field, values: number[] | undefined): void {
  draft[field] = values?.[0] ?? draft[field];
}

// The failed save: the field a refusal names ('general' for any other failure) and the text to show.
const failure = computed(() => {
  const error = save.error.value;

  if (!error)
    return null;

  const detail = error instanceof ApiError
    ? error.detail
    : undefined;
  const field = lookup(audioMixRefusals, detail);

  return field === undefined
    ? { field: 'general', text: errorText(error, t) }
    : { field, text: t(`dashboard.overlays.audioMix.errors.${detail}`) };
});
</script>

<template>
  <PanelCard
    data-view="audio-mix"
    pad
    :flush="flush"
    :title="$t('dashboard.overlays.audioMix.title')"
    :description="$t('dashboard.overlays.audioMix.description')"
    :state="state"
    :error-text="$t('dashboard.overlays.audioMix.loadError')"
    :error="mix.error.value"
    @retry="mix.refetch()"
  >
    <RowGroup v-if="stored">
      <!-- list-order: the fixed order of the mix: master, then speech, then music ducking -->
      <div v-for="row in rows" :key="row.field">
        <ActionRow
          :title="$t(`dashboard.overlays.audioMix.${row.text}.title`)"
          :description="$t(`dashboard.overlays.audioMix.${row.text}.description`)"
          :hint="hintOf(row.field)"
        >
          <Button
            v-if="row.field === 'masterVolume'"
            variant="ghost"
            size="icon"
            class="[--button-icon:20px]! max-md:[--button-height:44px]!"
            data-action="mute"
            :aria-pressed="muted"
            :aria-label="$t('dashboard.overlays.audioMix.mute')"
            :title="$t(muted ? 'dashboard.overlays.audioMix.unmute' : 'dashboard.overlays.audioMix.mute')"
            :disabled="save.isPending.value"
            :disabled-reason="writable ? undefined : $t('common.readOnly')"
            :loading="save.isPending.value && sent === 'mute'"
            @click="toggleMute"
          >
            <Muted v-if="muted" class="size-5 text-destructive" />
            <Loud v-else class="size-5" />
          </Button>
          <Slider
            class="w-40"
            :model-value="[draft[row.field]]"
            :min="lowestOf(row.field)"
            :max="highestOf(row.field)"
            :step="1"
            :disabled="!writable"
            :thumb-label="$t(`dashboard.overlays.audioMix.${row.text}.title`)"
            :aria-label="$t(`dashboard.overlays.audioMix.${row.text}.title`)"
            @update:model-value="slide(row.field, $event)"
            @value-commit="commit(row.field)"
          />
          <Input
            :model-value="draft[row.field]"
            type="number"
            :min="lowestOf(row.field)"
            :max="highestOf(row.field)"
            class="w-20"
            :data-audio-mix="row.field"
            :disabled="!writable"
            :aria-label="$t(`dashboard.overlays.audioMix.${row.text}.title`)"
            @update:model-value="draft[row.field] = Number($event)"
            @blur="commit(row.field)"
            @keydown.enter="commit(row.field)"
          />
        </ActionRow>
        <InlineNotice
          v-if="failure?.field === row.field"
          tone="error"
          compact
          class="px-3 pb-2"
          :data-audio-mix-error="row.field"
        >
          {{ failure?.text }}
        </InlineNotice>
      </div>
      <InlineNotice
        v-if="failure?.field === 'general'"
        tone="error"
        compact
        class="px-3 py-2"
        data-audio-mix-error="general"
      >
        {{ failure?.text }}
      </InlineNotice>
    </RowGroup>
    <template v-if="stored && writable" #footer>
      <Button
        variant="ghost"
        size="sm"
        data-action="reset-defaults"
        :disabled="save.isPending.value"
        :disabled-reason="atDefaults ? $t('common.off.atDefaults') : undefined"
        :loading="save.isPending.value && sent === 'reset'"
        @click="resetToDefaults"
      >
        {{ $t("common.resetToDefaults") }}
      </Button>
    </template>
  </PanelCard>
</template>
