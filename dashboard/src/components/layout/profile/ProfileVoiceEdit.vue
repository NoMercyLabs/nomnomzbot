<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Picks the voice for one person from the channel's voice catalog, or puts them back on the channel voice.
// The search asks the bot, so a catalog of thousands stays one short list.
import { refDebounced } from '@vueuse/core';
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import Check from '~icons/nnz/check';

import { useSetPersonVoice, useTtsVoices, type TtsVoice } from '@/api/tts';
import FormDialog from '@/components/layout/FormDialog.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useSaveFailure } from '@/composables/useSaveFailure';
import type { PersonRef } from '@/lib/person';
import PlaySampleButton from '@/views/dashboard/tts/PlaySampleButton.vue';
import { localeLabel } from '@/views/dashboard/tts/voiceGroups';

const SEARCH_DELAY_MS = 250;

const props = defineProps<{
  who: PersonRef;
  name: string;
  voiceId: string | null;
}>();
const open = defineModel<boolean>('open', { required: true });

const { locale } = useI18n();
const { channelId } = useCurrentChannel();
const setVoice = useSetPersonVoice(channelId);
const { failure, clear, attempt } = useSaveFailure();

const search = ref('');
const asked = refDebounced(search, SEARCH_DELAY_MS);
// null is the channel voice.
const chosen = ref<TtsVoice | null>(null);
const chosenId = ref<string | null>(null);

const catalog = useTtsVoices(
  () =>
    open.value
      ? channelId.value
      : null,
  () => ({ q: asked.value }),
);
const voices = computed(() =>
  (catalog.data.value?.pages ?? []).flatMap((page) =>
    page.voices));

watch(open, (isOpen: boolean) => {
  if (!isOpen) return;

  search.value = '';
  chosen.value = null;
  chosenId.value = props.voiceId;
  clear();
});

function pick(voice: TtsVoice | null): void {
  chosen.value = voice;
  chosenId.value = voice?.id ?? null;
}

async function save(): Promise<void> {
  const change = {
    person: props.who,
    name: props.name,
    voice: chosen.value,
  };
  const unchanged = chosenId.value === props.voiceId;

  if (unchanged || await attempt(() => setVoice.mutateAsync(change))) {
    open.value = false;
  }
}

// A failed or running search is not a miss.
const noVoice = computed(() =>
  asked.value.trim() !== '' &&
  catalog.isSuccess.value &&
  !catalog.isFetching.value &&
  voices.value.length === 0);
</script>

<template>
  <FormDialog
    v-model:open="open"
    data-profile-voice-dialog
    :title="$t('profile.voice.editTitle', { name })"
    :description="$t('profile.voice.editDescription')"
    :action="$t('profile.voice.save')"
    :pending="setVoice.isPending.value"
    :error="failure"
    @submit="save"
  >
    <Input
      v-model="search"
      data-profile-voice-search
      type="search"
      autofocus
      :aria-label="$t('profile.voice.search')"
      :placeholder="$t('profile.voice.search')"
    />
    <RowGroup role="radiogroup" :aria-label="$t('profile.voice.title')">
      <SummaryRow
        data-profile-voice-option="channel"
        pick
        role="radio"
        :aria-checked="chosenId === null"
        :selected="chosenId === null"
        :title="$t('profile.voice.channel')"
        :detail="$t('profile.voice.channelDetail')"
        @click="pick(null)"
      >
        <template #leading>
          <Check class="size-4 flex-none" :class="chosenId === null ? '' : 'invisible'" aria-hidden="true" />
        </template>
      </SummaryRow>
      <SummaryRow
        v-for="voice in voices"
        :key="voice.id"
        :data-profile-voice-option="voice.id"
        pick
        small-end
        role="radio"
        :aria-checked="chosenId === voice.id"
        :selected="chosenId === voice.id"
        :title="voice.displayName"
        :detail="localeLabel(voice.locale, locale)"
        @click="pick(voice)"
      >
        <template #leading>
          <Check
            class="size-4 flex-none"
            :class="chosenId === voice.id ? '' : 'invisible'"
            aria-hidden="true"
          />
        </template>
        <template #trailing><PlaySampleButton :voice-id="voice.id" compact /></template>
      </SummaryRow>
    </RowGroup>
    <p v-if="noVoice" data-profile-voice-none role="status" class="text-sm text-muted-foreground">
      {{ $t('profile.voice.noMatch', { query: asked.trim() }) }}
    </p>
    <Button
      v-if="catalog.hasNextPage.value"
      data-profile-voice-more
      type="button"
      variant="ghost"
      size="sm"
      :disabled="catalog.isFetchingNextPage.value"
      @click="catalog.fetchNextPage()"
    >
      {{ $t('profile.voice.more') }}
    </Button>
  </FormDialog>
</template>
