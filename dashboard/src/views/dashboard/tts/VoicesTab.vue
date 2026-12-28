<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { refDebounced, useLocalStorage } from '@vueuse/core';
import Check from '~icons/nnz/check';
import WaveForm from '~icons/nnz/wave-form';
import { computed, ref, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useSetTtsVoice,
  useTtsConfig,
  useTtsVoices,
  voiceFamily,
  voiceFamilyOrder,
  type TtsVoice,
} from '@/api/tts';
import BoardCell from '@/components/layout/BoardCell.vue';
import BoardGrid from '@/components/layout/BoardGrid.vue';
import type { BoardPanel } from '@/components/layout/board';
import EmptyState from '@/components/layout/EmptyState.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import PanelSkeleton from '@/components/layout/PanelSkeleton.vue';
import SearchField from '@/components/layout/SearchField.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import VirtualList from '@/components/layout/VirtualList.vue';
import { Button } from '@/components/ui/button';
import { useDelayedBusy } from '@/composables/useDelayedBusy';
import { usePanelState, type PanelState } from '@/composables/usePanelState';
import { useScrollFade } from '@/composables/useScrollFade';
import { useWheelSideways } from '@/composables/useWheelSideways';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useProviderName } from '@/composables/useProviderName';
import { humanize } from '@/lib/text';

import PlaySampleButton from './PlaySampleButton.vue';
import { groupVoices, localeLabel, type VoiceListItem } from './voiceGroups';

const ROW_HEIGHT = 56;
const SEARCH_DELAY = 250;
const ALL = 'all';
const SEPARATOR = ' · ';
const SHOWN_STYLES = 2;

const { t, te, locale } = useI18n();
const chipRow = useTemplateRef('chipRow');
const chipFade = useScrollFade(() => chipRow.value);

useWheelSideways(() => chipRow.value);

const providerName = useProviderName();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const config = useTtsConfig(channelId);
const search = ref('');
const family = useLocalStorage<string>('nnz.tts.voiceFamily', ALL);
const asked = refDebounced(search, SEARCH_DELAY);
const catalog = useTtsVoices(channelId, () => ({ q: asked.value }));
const pick = useSetTtsVoice(channelId);

const loaded = computed<TtsVoice[]>(() =>
  (catalog.data.value?.pages ?? []).flatMap((page) => page.voices),
);

// The bot may keep saying hasMore on its last page; once the loaded voices reach the total it returned, none is left.
const hasMore = computed<boolean>(() => {
  const total = catalog.data.value?.pages[0]?.total;

  return (
    catalog.hasNextPage.value &&
    (total === null || total === undefined || loaded.value.length < total)
  );
});

// The language chips filter the loaded pages; the server has no language-family filter.
const visible = computed<TtsVoice[]>(() =>
  family.value === ALL
    ? loaded.value
    : loaded.value.filter((voice) => voiceFamily(voice.locale) === family.value),
);

const field = useTemplateRef<InstanceType<typeof SearchField>>('field');
const emptyKind = computed<'none' | 'noMatch' | 'filtered'>(() => {
  if (asked.value.trim() !== '')
    return 'noMatch';

  return family.value === ALL
    ? 'none'
    : 'filtered';
});

// Takes away what hides the voices: the search first, else the language chip.
function clearEmpty(): void {
  if (emptyKind.value === 'noMatch') {
    search.value = '';
    field.value?.focus();

    return;
  }

  family.value = ALL;
}

const items = computed<VoiceListItem[]>(() => groupVoices(visible.value, locale.value));

type Chip = {
  value: string;
  label: string;
  count: string;
};

function familyCount(value: string): number {
  return value === ALL
    ? loaded.value.length
    : loaded.value.filter((voice) => voiceFamily(voice.locale) === value).length;
}

// While pages are missing, a language with no loaded voice shows its bare name: "0+" would read as none at all, and
// an ellipsis reads as a cut label.
function chipCount(loadedCount: number): string {
  if (!hasMore.value)
    return String(loadedCount);

  return loadedCount === 0
    ? ''
    : `${loadedCount}+`;
}

const chips = computed<Chip[]>(() =>
  [ALL, ...voiceFamilyOrder].map(
    (value) =>
      ({
        value,
        label: t(`dashboard.tts.voices.family.${value}`),
        count: chipCount(familyCount(value)),
      }) as const satisfies Chip,
  ),
);

// The server pages by provider and locale, so a language can sit on a page that is not loaded yet.
watch(
  () => [family.value, hasMore.value, catalog.isFetchingNextPage.value] as const,
  ([chosenFamily, more, fetching]) => {
    if (chosenFamily !== ALL && more && !fetching) {
      catalog.fetchNextPage();
    }
  },
  { immediate: true },
);

// The search box and the chips live inside the panel, so a new search must not swap the panel for a skeleton.
const settled = ref(false);

watch(
  () => catalog.data.value,
  (data) => {
    if (data !== undefined) {
      settled.value = true;
    }
  },
  { immediate: true },
);

const panelState = computed<PanelState>(() => {
  if (catalog.isError.value)
    return 'error';

  if (settled.value)
    return 'ready';

  return 'loading';
});

// The rows under the search box: they stay while the next search loads. The box itself never dims.
const listState = usePanelState(catalog, () =>
  visible.value.length === 0);
const refreshing = useDelayedBusy(catalog.isPlaceholderData);

const chosen = computed<string | null>(() => config.data.value?.defaultVoiceId ?? null);
const current = computed<TtsVoice | undefined>(() =>
  loaded.value.find((voice) => voice.id === chosen.value),
);

// Only a total the bot returned is shown; the loaded pages never stand in for it.
const subtitle = computed<string | undefined>(() => {
  const total = catalog.data.value?.pages[0]?.total;

  return total === null || total === undefined
    ? undefined
    : t('dashboard.tts.voices.subtitle', { total });
});

// While the server has more pages, the loaded voices are not the whole catalog, so the count says "the first".
const count = computed<string>(() => {
  const params = {
    shown: visible.value.length,
    loaded: loaded.value.length,
  };

  if (!hasMore.value)
    return t('dashboard.tts.voices.count', params);

  return visible.value.length === loaded.value.length
    ? t('dashboard.tts.voices.countLoaded', params)
    : t('dashboard.tts.voices.countFirst', params);
});

function genderLabel(gender: string): string {
  const key = `dashboard.tts.voices.gender.${gender.toLowerCase()}`;

  return te(key)
    ? t(key)
    : humanize(gender);
}

// The locale is not repeated: the group heading above the row already names it.
function detail(voice: TtsVoice): string {
  return [genderLabel(voice.gender), voice.styles.slice(0, SHOWN_STYLES).join(', ')]
    .filter((part) => part !== '')
    .join(SEPARATOR);
}

const currentName = computed<string | null>(() => current.value?.displayName ?? chosen.value);

const currentDetail = computed<string>(() =>
  [
    current.value
      ? `${localeLabel(current.value.locale, locale.value)}${SEPARATOR}${genderLabel(current.value.gender)}`
      : '',
    config.data.value
      ? providerName(config.data.value.defaultProvider)
      : '',
  ]
    .filter((part) => part !== '')
    .join(SEPARATOR),
);

function choose(voice: TtsVoice): void {
  if (can('tts:config:write') && voice.id !== chosen.value) {
    pick.mutate({
      voiceId: voice.id,
      name: voice.displayName,
      provider: voice.provider,
    });
  }
}

const panels = computed(
  () =>
    [
      { id: 'voices', label: t('dashboard.tts.voices.title') },
      { id: 'current', label: t('dashboard.tts.voices.current.title') },
    ] as const satisfies readonly BoardPanel[],
);
</script>

<template>
  <BoardGrid :panels="panels" :rows="2">
    <BoardCell panel="voices" :span="7" :rows="2">
      <PanelCard
        :title="$t('dashboard.tts.voices.title')"
        :description="subtitle"
        tier="lead"
        pad
        still
        :state="panelState"
        :error-text="$t('dashboard.tts.voices.error')"
        :error="catalog.error.value"
        @retry="catalog.refetch()"
      >
        <div class="flex h-full min-h-0 flex-col gap-3">
          <SearchField
            ref="field"
            v-model="search"
            class="w-full flex-none"
            :placeholder="$t('dashboard.tts.voices.search')"
          />

          <div
            ref="chipRow"
            role="group"
            :aria-label="$t('dashboard.tts.voices.language')"
            class="flex flex-none gap-1.5 overflow-x-auto scrollbar-none sm:flex-wrap sm:overflow-visible"
            :class="chipFade"
          >
            <Button
              v-for="chip in chips"
              :key="chip.value"
              :data-voice-family="chip.value"
              type="button"
              variant="outline"
              size="sm"
              class="h-7! gap-1.5! px-2.5!"
              :class="
                family === chip.value
                  ? 'bg-accent text-accent-foreground dark:bg-accent dark:hover:bg-accent'
                  : ''
              "
              :aria-pressed="family === chip.value"
              @click="family = chip.value"
            >
              {{ chip.label }}
              <span v-if="chip.count !== ''" class="text-muted-foreground tabular-nums">{{
                chip.count
              }}</span>
            </Button>
          </div>

          <PanelSkeleton
            v-if="listState === 'loading'"
            class="flex-none"
            shape="list"
            :count="6"
            :aria-label="$t('dashboard.tts.voices.loading')"
            aria-busy="true"
          />
          <EmptyState
            v-else-if="visible.length === 0"
            :kind="emptyKind"
            :query="asked.trim()"
            :description="emptyKind === 'noMatch' ? undefined : $t('dashboard.tts.voices.empty')"
            :clearable="emptyKind !== 'none'"
            @clear="clearEmpty"
          />
          <VirtualList
            v-else
            class="-mx-2 min-h-80 flex-1 transition-opacity max-md:h-[60dvh] max-md:flex-none"
            :class="refreshing ? 'opacity-60' : ''"
            :aria-busy="refreshing || undefined"
            :items="items"
            :item-key="(item: VoiceListItem) => item.key"
            :estimate-size="ROW_HEIGHT"
            :label="$t('dashboard.tts.voices.title')"
          >
            <template #default="{ item }">
              <div
                v-if="item.kind === 'heading'"
                data-voice-group
                class="px-(--row-pad-x) pt-4 pb-1 text-xs font-medium text-muted-foreground"
              >
                {{ item.label }}
              </div>
              <SummaryRow
                v-else
                data-voice-row
                :data-voice-id="item.voice.id"
                :pick="can('tts:config:write')"
                :role="can('tts:config:write') ? 'radio' : undefined"
                :aria-checked="can('tts:config:write') ? item.voice.id === chosen : undefined"
                :selected="item.voice.id === chosen"
                :title="item.voice.displayName"
                :detail="detail(item.voice)"
                truncate
                @click="choose(item.voice)"
              >
                <template #leading>
                  <Check
                    class="size-4 flex-none"
                    :class="item.voice.id === chosen ? '' : 'invisible'"
                    aria-hidden="true"
                  />
                </template>
                <template #trailing><PlaySampleButton :voice-id="item.voice.id" /></template>
              </SummaryRow>
            </template>
          </VirtualList>
        </div>
        <template #footer>
          <span data-voice-count class="text-sm text-muted-foreground">{{ count }}</span>
          <Button
            v-if="hasMore"
            data-voice-more
            variant="outline"
            size="sm"
            :loading="catalog.isFetchingNextPage.value"
            @click="catalog.fetchNextPage()"
          >
            {{ $t("dashboard.tts.voices.more") }}
          </Button>
          <span class="text-xs text-muted-foreground sm:ml-auto">{{
            $t("dashboard.tts.voices.hint")
          }}</span>
        </template>
      </PanelCard>
    </BoardCell>
    <BoardCell panel="current" :span="5">
      <PanelCard :title="$t('dashboard.tts.voices.current.title')" tier="quiet" pad>
        <div
          v-if="chosen !== null"
          data-current-voice
          class="flex items-center gap-3 rounded-xl border border-border p-3"
        >
          <span
            class="flex size-10 flex-none items-center justify-center rounded-lg bg-muted text-muted-foreground"
          >
            <WaveForm class="size-5" aria-hidden="true" />
          </span>
          <span class="min-w-0 flex-1">
            <span class="block text-sm font-medium wrap-break-word">{{ currentName }}</span>
            <span class="block text-sm text-muted-foreground">{{ currentDetail }}</span>
            <span
              v-if="config.data.value?.followsPlatformDefaultVoice"
              class="block text-sm text-muted-foreground"
            >
              {{ $t("dashboard.tts.voices.current.platform") }}
            </span>
          </span>
          <PlaySampleButton :voice-id="chosen" />
        </div>
        <p v-else data-current-voice class="text-sm text-muted-foreground">
          {{ $t("dashboard.tts.voices.current.none") }}
        </p>
      </PanelCard>
    </BoardCell>
  </BoardGrid>
</template>
