<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The form behind "What viewers see". The page shows the server's values with the person's edits laid over them.
// A refused save keeps the edits, so nothing typed is lost.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import ChevronDown from '~icons/nnz/chevron-down';

import {
  CATEGORY_CONTENT_LABEL,
  EDITABLE_CONTENT_LABELS,
  STREAM_LANGUAGES,
  useSaveStreamInfo,
  useStreamHistory,
  useStreamInfo,
  type PastStream,
  type StreamInfo,
  type StreamInfoDraft,
} from '@/api/stream';
import PageActionFooter from '@/components/layout/PageActionFooter.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import OptionSelect, { type Choice } from '@/components/layout/OptionSelect.vue';
import { Button } from '@/components/ui/button';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import { FieldLabel } from '@/components/ui/field';
import { Textarea } from '@/components/ui/textarea';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { useUnsavedGuard } from '@/composables/useUnsavedGuard';
import { merge } from '@/lib/array';
import { byText } from '@/lib/order';

import CategoryPicker from './CategoryPicker.vue';
import TagInput from './TagInput.vue';

// Twitch cuts a title at 140 characters.
const TITLE_MAX: number = 140;
const RECENT_TITLES: number = 5;

const { t, locale } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const canEdit = computed(() => can('channel:title:write'));
const infoQuery = useStreamInfo(channelId);
const historyQuery = useStreamHistory(channelId);
const save = useSaveStreamInfo(channelId);

const draft = ref<Partial<StreamInfoDraft>>({});
const info = computed<StreamInfo | null>(() => infoQuery.data.value ?? null);
const state = usePanelState(infoQuery, (data: StreamInfo | null) =>
  data === null);

const form = computed(() => ({
  title: draft.value.title ?? info.value?.title ?? '',
  gameName: draft.value.gameName ?? info.value?.gameName ?? '',
  tags: draft.value.tags ?? [...(info.value?.tags ?? [])],
  contentLabels: draft.value.contentLabels ?? [...(info.value?.contentLabels ?? [])],
  isBrandedContent: draft.value.isBrandedContent ?? info.value?.isBrandedContent ?? false,
  language: draft.value.language ?? info.value?.language ?? '',
}) as const satisfies StreamInfoDraft);

const sameList = (a: string[], b: string[]): boolean =>
  JSON.stringify([...a].sort()) === JSON.stringify([...b].sort());

const languageChanged = computed<boolean>(
  () => form.value.language !== (info.value?.language ?? ''),
);

const dirty = computed<boolean>(
  () =>
    form.value.title !== (info.value?.title ?? '') ||
    form.value.gameName !== (info.value?.gameName ?? '') ||
    JSON.stringify(form.value.tags) !== JSON.stringify(info.value?.tags ?? []) ||
    !sameList(form.value.contentLabels, [...(info.value?.contentLabels ?? [])]) ||
    form.value.isBrandedContent !== (info.value?.isBrandedContent ?? false) ||
    languageChanged.value,
);

// Twitch sets this one from the category, so it is shown and never switched.
const categoryLabelOn = computed<boolean>(() =>
  form.value.contentLabels.includes(CATEGORY_CONTENT_LABEL),
);

const history = computed<PastStream[]>(() => historyQuery.data.value ?? []);

const recentTitles = computed<string[]>(() => {
  const current = info.value?.title ?? '';
  const past = history.value
    .map((stream) => stream.title ?? '')
    .filter((title) => title !== '' && title !== current);

  return [...new Set(past)].slice(0, RECENT_TITLES);
});

// The chosen category already shows above the search.
const recentCategories = computed<string[]>(() => [
  ...new Set(history.value
    .map((stream) => stream.gameName ?? '')
    .filter((name) => name !== '' && name !== form.value.gameName)),
]);

const titlesOpen = ref<boolean>(false);
const labelsOpen = ref<boolean>(false);

// The labels that are on, by name, so the closed list still says what viewers see.
const labelsOn = computed<string>(() => {
  const on = [...EDITABLE_CONTENT_LABELS, CATEGORY_CONTENT_LABEL]
    .filter((label) => form.value.contentLabels.includes(label))
    .map((label) => t(`dashboard.stream.info.label.${label}`));
  const names = form.value.isBrandedContent
    ? merge(on, [t('dashboard.stream.info.label.branded')])
    : on;

  return names.length === 0
    ? t('dashboard.stream.info.labelsNone')
    : names.join(', ');
});

function pickTitle(title: string): void {
  setTitle(title);
  titlesOpen.value = false;
}

const OTHER_LANGUAGE = 'other';

// Twitch calls American Sign Language "asl" and Hong Kong Chinese "zh-hk"; Intl knows them by "ase" and "zh-HK".
// Only the name lookup uses these.
const NAME_CODES = new Map([
  ['asl', 'ase'],
  ['zh-hk', 'zh-HK'],
]);
const ASL_LANGUAGE = 'asl';

// A language is named in the dashboard language; "other" has no name of its own, so it has a key. So does a
// language the runtime cannot name (it answers with the code it was asked about).
function languageName(code: string): string {
  if (code === '')
    return code;

  if (code === OTHER_LANGUAGE)
    return t('dashboard.stream.info.languageOther');

  const asked = NAME_CODES.get(code) ?? code;
  const named = new Intl.DisplayNames([locale.value], { type: 'language' }).of(asked) ?? asked;

  return named === asked && code === ASL_LANGUAGE
    ? t('dashboard.stream.info.languageAsl')
    : named;
}

const language = computed<string>(() => languageName(form.value.language));

const languageChoices = computed<Choice[]>(() => {
  const codes = form.value.language === '' || STREAM_LANGUAGES.some((code) => code === form.value.language)
    ? STREAM_LANGUAGES
    : merge(STREAM_LANGUAGES, [form.value.language]);

  return codes
    .map((code) => ({ value: code, label: languageName(code) }))
    .sort(byText((option) => option.label, locale.value));
});

function setTitle(value: string | number): void {
  draft.value = { ...draft.value, title: String(value).slice(0, TITLE_MAX) };
}

function setGame(value: string): void {
  draft.value = { ...draft.value, gameName: value };
}

function setTags(value: string[]): void {
  draft.value = { ...draft.value, tags: value };
}

function setLabel(id: string, on: boolean): void {
  const others = form.value.contentLabels.filter((label) => label !== id);

  draft.value = {
    ...draft.value,
    contentLabels: on
      ? [...others, id]
      : others,
  };
}

function setBranded(on: boolean): void {
  draft.value = { ...draft.value, isBrandedContent: on };
}

function setLanguage(value: string): void {
  draft.value = { ...draft.value, language: value };
}

function discard(): void {
  draft.value = {};
}

// True when Twitch took it. A refusal keeps the edits, and the error inbox says why.
async function submit(): Promise<boolean> {
  const sent = draft.value;
  const { language: chosen, ...rest } = form.value;
  const body = languageChanged.value
    ? { ...rest, language: chosen }
    : rest;

  try {
    await save.mutateAsync(body);
  } catch {
    return false;
  }

  // Someone who typed on during the save keeps what they typed.
  if (draft.value === sent) {
    discard();
  }

  return true;
}

// Typed work makes another tab or page ask first: save, discard or stay.
useUnsavedGuard({
  dirty: () => canEdit.value && dirty.value,
  save: submit,
  discard,
});
</script>

<template>
  <PanelCard
    :title="t('dashboard.stream.info.title')"
    :description="t('dashboard.stream.info.description')"
    tier="lead"
    pad
    :state="state"
    :empty-text="t('dashboard.stream.info.error')"
    :error-text="t('dashboard.stream.info.error')"
    :error="infoQuery.error.value"
    @retry="infoQuery.refetch()"
  >
    <!-- Each field is inert on its own, so a reader can still open the content labels. -->
    <div class="flex flex-col gap-6">
      <div class="flex flex-col gap-2" :inert="!canEdit">
        <div class="flex items-baseline justify-between">
          <FieldLabel for="stream-title">{{
            t("dashboard.stream.info.titleLabel")
          }}</FieldLabel>
          <span class="text-sm text-muted-foreground tabular-nums">
            {{ t("dashboard.stream.info.titleCount", { count: form.title.length }) }}
          </span>
        </div>
        <Textarea
          id="stream-title"
          :maxlength="TITLE_MAX"
          rows="2"
          :model-value="form.title"
          @update:model-value="setTitle"
        />
        <!-- Long titles filled the page (Stoney, 2026-12-07: "a crap ton of text"), so the old ones stay closed and
             take one line each. Discard brings back the title the channel has now. -->
        <Collapsible
          v-if="recentTitles.length > 0"
          v-model:open="titlesOpen"
          :unmount-on-hide="false"
        >
          <CollapsibleTrigger as-child>
            <Button variant="ghost" size="sm" data-action="recent-titles">
              {{ t("dashboard.stream.info.recentTitles") }}
              <ChevronDown
                class="size-4 transition-transform"
                :class="titlesOpen ? 'rotate-180' : undefined"
                aria-hidden="true"
              />
            </Button>
          </CollapsibleTrigger>
          <CollapsibleContent class="pt-2">
            <RowGroup>
              <button
                v-for="title in recentTitles"
                :key="title"
                type="button"
                data-recent-title
                :title="title"
                class="block min-h-9 w-full truncate rounded-(--row-radius) px-(--row-pad-x) py-1.5 text-left text-sm hover:bg-foreground/5 max-md:whitespace-normal"
                @click="pickTitle(title)"
              >
                {{ title }}
              </button>
            </RowGroup>
          </CollapsibleContent>
        </Collapsible>
      </div>

      <div class="flex flex-col gap-2" :inert="!canEdit">
        <span class="text-sm font-medium">{{ t("dashboard.stream.info.category") }}</span>
        <CategoryPicker
          v-if="canEdit"
          :model-value="form.gameName"
          :channel-id="channelId"
          :recent="recentCategories"
          @update:model-value="setGame"
        />
        <p v-else class="text-sm">{{ form.gameName }}</p>
      </div>

      <div class="flex flex-col gap-2" :inert="!canEdit">
        <span class="text-sm font-medium">{{ t("dashboard.stream.info.tags") }}</span>
        <TagInput :model-value="form.tags" @update:model-value="setTags" />
      </div>

      <div class="flex flex-col gap-1" :inert="!canEdit">
        <span class="text-sm font-medium">{{ t("dashboard.stream.info.language") }}</span>
        <OptionSelect
          v-if="canEdit"
          data-field="stream-language"
          :aria-label="t('dashboard.stream.info.language')"
          :options="languageChoices"
          :model-value="form.language"
          searchable
          :search-placeholder="t('dashboard.stream.info.languageSearch')"
          :empty-text="t('dashboard.stream.info.languageNone')"
          @update:model-value="setLanguage"
        />
        <span v-else class="text-sm">{{ language }}</span>
      </div>

      <Collapsible v-model:open="labelsOpen" :unmount-on-hide="false">
        <div class="flex items-center justify-between gap-3">
          <div class="min-w-0">
            <span class="block text-sm font-medium">{{ t("dashboard.stream.info.labels") }}</span>
            <span data-slot="labels-on" class="block text-sm text-muted-foreground">{{ labelsOn }}</span>
          </div>
          <CollapsibleTrigger as-child>
            <Button variant="ghost" size="sm" data-action="content-labels">
              {{ canEdit ? t("dashboard.stream.info.labelsChange") : t("dashboard.stream.info.labelsShow") }}
              <ChevronDown
                class="size-4 transition-transform"
                :class="labelsOpen ? 'rotate-180' : undefined"
                aria-hidden="true"
              />
            </Button>
          </CollapsibleTrigger>
        </div>
        <CollapsibleContent class="pt-2">
          <RowGroup>
            <SettingRow
              v-for="label in EDITABLE_CONTENT_LABELS"
              :key="label"
              :title="t(`dashboard.stream.info.label.${label}`)"
              :readonly="!canEdit"
              :model-value="form.contentLabels.includes(label)"
              @update:model-value="setLabel(label, $event)"
            />
            <SettingRow
              :title="t('dashboard.stream.info.label.branded')"
              :description="t('dashboard.stream.info.label.brandedHint')"
              :readonly="!canEdit"
              :model-value="form.isBrandedContent"
              @update:model-value="setBranded"
            />
            <SettingRow
              v-if="categoryLabelOn"
              :title="t('dashboard.stream.info.label.MatureGame')"
              :description="t('dashboard.stream.info.label.MatureGameHint')"
              readonly
              :model-value="true"
            />
          </RowGroup>
        </CollapsibleContent>
      </Collapsible>

      <PageActionFooter v-if="canEdit">
        <div class="flex flex-1 items-center justify-end gap-2">
          <Button
            variant="ghost"
            :disabled-reason="dirty ? undefined : $t('common.off.nothingToUndo')"
            @click="discard"
          >{{ t("dashboard.stream.info.discard") }}</Button>
          <Button
            :loading="save.isPending.value"
            :disabled-reason="dirty ? undefined : $t('common.off.noChanges')"
            @click="submit"
          >{{
            t("dashboard.stream.info.save")
          }}</Button>
        </div>
      </PageActionFooter>
    </div>
  </PanelCard>
</template>
