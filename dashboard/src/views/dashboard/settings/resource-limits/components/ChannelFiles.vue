<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel's media files next to the storage they use, so a full storage can be freed here. The dialog
// first counts what still shows or plays the file.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { fetchAssetBlastRadius, useAssets, useDeleteAsset, type ChannelAsset } from '@/api/assets';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowEditDelete from '@/components/layout/RowEditDelete.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';
import { formatBytes } from '@/lib/number';
import { byText } from '@/lib/order';
import { blastLines } from '@/views/dashboard/scripts/components/blastLines';

const { t, te, locale } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const assets = useAssets(channelId);
const remove = useDeleteAsset(channelId);

const state = usePanelState(assets, (files) =>
  files.length === 0);
const rows = computed<ChannelAsset[]>(() =>
  [...(assets.data.value ?? [])].sort(byText((file: ChannelAsset) =>
    file.displayName)));

const deleting = ref<ChannelAsset | null>(null);
const counting = ref(false);
const consequences = ref<string[]>([]);
const failure = ref<string | undefined>(undefined);

async function ask(file: ChannelAsset): Promise<void> {
  deleting.value = file;
  counting.value = true;
  consequences.value = [];
  failure.value = undefined;

  try {
    const lines = blastLines(await fetchAssetBlastRadius(file.id), t, te);

    consequences.value = lines.length > 0
      ? lines
      : [t('dashboard.settings.resourceLimits.files.delete.nothing')];
  } catch (error) {
    failure.value = errorText(error, t);
  } finally {
    counting.value = false;
  }
}

async function confirmDelete(): Promise<void> {
  const target = deleting.value;

  if (target === null) return;

  failure.value = undefined;

  try {
    await remove.mutateAsync(target.id);
    deleting.value = null;
  } catch (error) {
    failure.value = errorText(error, t);
  }
}
</script>

<template>
  <PanelCard
    data-panel="channel-files"
    tier="quiet"
    pad
    :title="$t('dashboard.settings.resourceLimits.files.title')"
    :description="$t('dashboard.settings.resourceLimits.files.description')"
    :state="state"
    :empty-text="$t('dashboard.settings.resourceLimits.files.empty')"
    :error-text="$t('dashboard.settings.resourceLimits.files.error')"
    :error="assets.error.value"
    @retry="assets.refetch()"
  >
    <RowGroup>
      <SummaryRow
        v-for="file in rows"
        :key="file.id"
        data-file-row
        truncate
        small-end
        :title="file.displayName"
        :detail="formatBytes(Number(file.sizeBytes), locale)"
      >
        <template #trailing>
          <RowEditDelete
            v-if="can('sounds:write')"
            :editable="false"
            :edit-label="file.displayName"
            :delete-label="$t('dashboard.settings.resourceLimits.files.delete.open', {
              name: file.displayName,
            })"
            @delete="ask(file)"
          />
        </template>
      </SummaryRow>
    </RowGroup>
  </PanelCard>
  <ConfirmDialog
    :open="deleting !== null"
    :title="$t('dashboard.settings.resourceLimits.files.delete.title', {
      name: deleting?.displayName ?? '',
    })"
    :description="$t('dashboard.settings.resourceLimits.files.delete.description')"
    :action="$t('dashboard.settings.resourceLimits.files.delete.action')"
    :consequences="consequences"
    :error="failure"
    :pending="counting || remove.isPending.value"
    @update:open="deleting = null"
    @confirm="confirmDelete"
  />
</template>
