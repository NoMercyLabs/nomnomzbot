<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->

<script setup lang="ts">
// The channel's sound clips: upload a new one, change its name, volume, cooldown, chat word and who may play it,
// switch it on or off, and delete it. A delete first counts the places that use the clip and shows the count.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useDeleteSoundClip,
  useSaveSoundClip,
  useSoundClips,
  type SoundClip,
} from '@/api/soundClips';
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PageCreateButton from '@/components/layout/PageCreateButton.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import ResourceList from '@/components/layout/ResourceList.vue';
import ShowMoreFooter from '@/components/layout/ShowMoreFooter.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useScreenFrom } from '@/composables/useLayout';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';
import { durationText } from '@/lib/time';

import SoundClipAddDialog from './SoundClipAddDialog.vue';
import SoundClipEditor from './SoundClipEditor.vue';
import { changeFromForm, editFormFrom } from './soundClipForm';

const pageSize = 50;

const { t, n, locale } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();

const limit = ref(pageSize);
const clips = useSoundClips(channelId, limit);
const save = useSaveSoundClip(channelId);
const remove = useDeleteSoundClip(channelId);

const rows = computed(() => clips.data.value?.clips ?? []);
const hasMore = computed(() => clips.data.value?.hasMore === true);
const remaining = computed<number>(() => (clips.data.value?.total ?? 0) - rows.value.length);
const listState = usePanelState(clips, (page) =>
  page.clips.length === 0);

const tablet = useScreenFrom('tablet');
const sort = useListSortControl<'name' | 'length' | 'volume'>('sounds', () => [
  { value: 'name', label: t('listSort.keys.name') },
  { value: 'length', label: t('dashboard.sounds.sortLength') },
  {
    value: 'volume',
    label: t('dashboard.sounds.sortVolume'),
    newestFirst: true,
  },
]);

function numberOf(clip: SoundClip, key: string): number {
  return key === 'volume'
    ? Number(clip.defaultVolume)
    : Number(clip.durationMs);
}

function detailOf(clip: SoundClip): string {
  const length = durationText(Number(clip.durationMs), locale.value);
  const word = clip.triggerWord
    ? t('dashboard.sounds.trigger', { word: clip.triggerWord })
    : '';
  const volume = t('dashboard.sounds.volume', { volume: n(Number(clip.defaultVolume)) });

  return [clip.name, word, volume, length]
    .filter(Boolean)
    .join(' · ');
}

const addOpen = ref(false);
const actionError = ref<string | undefined>(undefined);

function onError(failure: Error): void {
  actionError.value = errorText(failure, t);
}

function toggle(clip: SoundClip): void {
  const change = changeFromForm(editFormFrom(clip), !clip.isEnabled);

  actionError.value = undefined;
  save.mutate({ id: clip.id, change }, { onError });
}

function removeClip(clip: SoundClip, close: () => void): void {
  actionError.value = undefined;
  close();
  remove.mutate(clip.id, { onError });
}

function loadMore(): void {
  limit.value += pageSize;
}
</script>

<template>
  <PageHeader :title="t('dashboard.sounds.title')">
    <template #actions>
      <PageCreateButton
        v-if="can('sounds:write')"
        data-sound-new
        :label="t('dashboard.sounds.new')"
        @create="addOpen = true"
      />
    </template>
    <template v-if="tablet" #bar>
      <ListSort v-bind="sort.control.value" />
    </template>
  </PageHeader>
  <ResourceList
    words="dashboard.sounds"
    pane-key="sound"
    :rows="rows"
    :state="listState"
    :sort="sort"
    :sort-in-head="!tablet"
    :name-of="(clip) => clip.displayName"
    :detail-of="detailOf"
    :number-of="numberOf"
    :action-error="actionError"
    :is-off="(clip) => !clip.isEnabled && can('sounds:write')"
    :can-create="can('sounds:write')"
    @create="addOpen = true"
    :error="clips.error.value"
    @retry="clips.refetch()"
  >
    <template #trailing="{ row }">
      <GatedSwitch
        action="sounds:write"
        data-sound-enabled
        :model-value="row.isEnabled"
        :disabled="save.isPending.value"
        :aria-label="t('dashboard.sounds.enabled', { name: row.displayName })"
        @update:model-value="toggle(row)"
      />
    </template>
    <template v-if="hasMore" #footer>
      <ShowMoreFooter data-sound-more :remaining="remaining" @more="loadMore" />
    </template>
    <template #editor="{ row, close }">
      <SoundClipEditor :key="row.id" :clip="row" @remove="removeClip(row, close)" />
    </template>
  </ResourceList>
  <SoundClipAddDialog v-model:open="addOpen" />
</template>
