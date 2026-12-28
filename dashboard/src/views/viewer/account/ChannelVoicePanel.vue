<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The person's own TTS voice in one channel. A pick changes only their own voice, read aloud only for their own
// words; the channel voice and every other viewer stay as they are.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { ApiError } from '@/api/errors';
import { useTtsVoices, type TtsVoice, type TtsVoicePage } from '@/api/tts';
import { useMyVoice, useSetMyVoice } from '@/api/viewerAccount';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SearchField from '@/components/layout/SearchField.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { merge } from '@/lib/array';
import { usePanelState, type PanelState } from '@/composables/usePanelState';
import { localeLabel } from '@/views/dashboard/tts/voiceGroups';

const props = defineProps<{ channelId: string | null }>();

const { locale } = useI18n();

function voicesOf(page: TtsVoicePage): TtsVoice[] {
  return page.voices;
}

const query = ref('');
const mine = useMyVoice(() => props.channelId);
const save = useSetMyVoice(() => props.channelId);
const catalog = useTtsVoices(() => props.channelId, () => ({ q: query.value }), 'own');
// The streamer's switch is off: that is a setting to explain, not a load that failed.
const closed = computed(
  () => catalog.error.value instanceof ApiError && catalog.error.value.serverCode === 'FEATURE_DISABLED',
);

const pages = computed<readonly TtsVoicePage[]>(() => catalog.data.value?.pages ?? []);
const voiceId = computed<string | null>(() => mine.data.value?.voiceId ?? null);
// The voice in use leads the list so it never hides below the search results.
const voices = computed<readonly TtsVoice[]>(() => {
  const all = pages.value.flatMap(voicesOf);

  return merge(
    all.filter((voice) => voice.id === voiceId.value),
    all.filter((voice) => voice.id !== voiceId.value),
  );
});
// The list needs the person's own voice too, or the panel would claim the channel voice is used.
const listState = usePanelState(
  {
    data: computed(() =>
      mine.data.value === undefined
        ? undefined
        : catalog.data.value?.pages),
    isPending: computed(() => catalog.isPending.value || mine.isPending.value),
    isError: computed(() => catalog.isError.value || mine.isError.value),
    isPlaceholderData: catalog.isPlaceholderData,
  },
  () => voices.value.length === 0,
);
const state = computed<PanelState>(() =>
  closed.value
    ? 'ready'
    : listState.value);

function retry(): void {
  void catalog.refetch();
  void mine.refetch();
}

function use(voice: TtsVoice): void {
  save.mutate(voice.id);
}
</script>

<template>
  <PanelCard
    pad
    :title="$t('viewer.account.voice.title')"
    :description="$t('viewer.account.voice.description')"
    :state="state"
    :empty-text="$t('viewer.account.voice.empty')"
    :error-text="$t('viewer.account.voice.error')"
    data-viewer-voice
    :error="catalog.error.value ?? mine.error.value"
    @retry="retry"
  >
    <template #actions>
      <Button
        v-if="voiceId !== null && !closed"
        variant="outline"
        size="sm"
        data-voice-reset
        :disabled="save.isPending.value"
        :loading="save.isPending.value && save.variables.value === null"
        @click="save.mutate(null)"
      >
        {{ $t('viewer.account.voice.reset') }}
      </Button>
    </template>
    <InlineNotice v-if="closed" tone="gated" data-voice-closed>
      {{ $t('viewer.account.voice.closed') }}
    </InlineNotice>
    <div v-else class="flex flex-col gap-3">
      <SearchField v-model="query" :placeholder="$t('viewer.account.voice.search')" />
      <p v-if="voiceId === null" class="text-sm text-muted-foreground" data-channel-voice>
        {{ $t('viewer.account.voice.channelVoice') }}
      </p>
      <!-- Below the tablet width the page is one scroll (owner rule 2026-10-21), so the list takes its full height. -->
      <RowGroup class="md:max-h-96 md:overflow-y-auto">
        <SummaryRow
          v-for="voice in voices"
          :key="voice.id"
          :title="voice.displayName"
          :detail="localeLabel(voice.locale, locale)"
          :selected="voice.id === voiceId"
          data-voice-row
        >
          <template #end>
            <Badge v-if="voice.id === voiceId" variant="secondary" class="mr-3">
              {{ $t('viewer.account.voice.inUse') }}
            </Badge>
            <Button v-else
                    variant="ghost"
                    size="sm"
                    data-voice-use
                    :disabled="save.isPending.value"
                    :loading="save.isPending.value && save.variables.value === voice.id"
                    @click="use(voice)"
            >
              {{ $t('viewer.account.voice.use') }}
            </Button>
          </template>
        </SummaryRow>
      </RowGroup>
    </div>
  </PanelCard>
</template>
