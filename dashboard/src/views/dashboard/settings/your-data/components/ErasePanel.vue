<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The two ways to end the use of your data. Opt out stops marketing, leaderboards and analytics use and keeps the
// data. Erase destroys it and cannot be undone: the bot counts what it would destroy first, and the dialog shows
// those counts before it asks.
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  fetchErasurePreview,
  useRequestErasure,
  useRequestOptBackIn,
  useRequestOptOut,
  type ErasurePreview,
  type OptOutReach,
} from '@/api/yourData';
import ActionRow from '@/components/layout/ActionRow.vue';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import FormDialog from '@/components/layout/FormDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { Button } from '@/components/ui/button';
import { errorText } from '@/lib/errors';

import ReachChoice from './ReachChoice.vue';

const { t, te } = useI18n();
const erase = useRequestErasure();
const optOut = useRequestOptOut();
const optBackIn = useRequestOptBackIn();

const eraseOpen = ref(false);
const optOutOpen = ref(false);
const optBackInOpen = ref(false);
const reach = ref<OptOutReach>('channel');
const consequences = ref<string[]>([]);
const failure = ref<string | undefined>(undefined);
const notice = ref<string | undefined>(undefined);

function categoryLabel(key: string): string {
  const path = `dashboard.settings.yourData.erase.category.${key}`;

  return te(path)
    ? t(path)
    : key.replaceAll('_', ' ');
}

function previewLines(preview: ErasurePreview): string[] {
  const lines = preview.categories
    .filter((category) => Number(category.rowCount) > 0)
    .map((category) =>
      t('dashboard.settings.yourData.erase.line', {
        count: Number(category.rowCount),
        what: categoryLabel(category.categoryKey),
      }));

  return lines.length > 0
    ? lines
    : [t('dashboard.settings.yourData.erase.nothing')];
}

// The count is read before the dialog opens: when it cannot be read, erasing is not offered.
async function askErase(): Promise<void> {
  failure.value = undefined;
  notice.value = undefined;

  try {
    consequences.value = previewLines(await fetchErasurePreview());
    eraseOpen.value = true;
  } catch (error) {
    failure.value = errorText(error, t);
  }
}

async function confirmErase(): Promise<void> {
  try {
    await erase.mutateAsync();
    notice.value = t('dashboard.settings.yourData.erase.requested');
  } catch (error) {
    failure.value = errorText(error, t);
  }

  eraseOpen.value = false;
}

// The reach starts at this channel each time a dialog opens, so an earlier choice never carries over.
function askOptOut(): void {
  reach.value = 'channel';
  optOutOpen.value = true;
}

function askOptBackIn(): void {
  reach.value = 'channel';
  optBackInOpen.value = true;
}

async function confirmOptOut(): Promise<void> {
  failure.value = undefined;
  notice.value = undefined;

  try {
    await optOut.mutateAsync(reach.value);
    notice.value = t('dashboard.settings.yourData.optOut.requested');
  } catch (error) {
    failure.value = errorText(error, t);
  }

  optOutOpen.value = false;
}

async function confirmOptBackIn(): Promise<void> {
  failure.value = undefined;
  notice.value = undefined;

  try {
    await optBackIn.mutateAsync(reach.value);
    notice.value = t('dashboard.settings.yourData.optBackIn.done');
  } catch (error) {
    failure.value = errorText(error, t);
  }

  optBackInOpen.value = false;
}
</script>

<template>
  <PanelCard
    data-panel="erase"
    tier="quiet"
    :title="$t('dashboard.settings.yourData.erase.title')"
    :description="$t('dashboard.settings.yourData.erase.description')"
  >
    <RowGroup>
      <ActionRow
        :title="$t('dashboard.settings.yourData.optOut.title')"
        :description="$t('dashboard.settings.yourData.optOut.description')"
      >
        <Button variant="outline" data-opt-out @click="askOptOut">
          {{ $t('dashboard.settings.yourData.optOut.action') }}
        </Button>
      </ActionRow>
      <ActionRow
        :title="$t('dashboard.settings.yourData.optBackIn.title')"
        :description="$t('dashboard.settings.yourData.optBackIn.description')"
      >
        <Button variant="outline" data-opt-back-in @click="askOptBackIn">
          {{ $t('dashboard.settings.yourData.optBackIn.action') }}
        </Button>
      </ActionRow>
      <ActionRow
        :title="$t('dashboard.settings.yourData.erase.rowTitle')"
        :description="$t('dashboard.settings.yourData.erase.rowDescription')"
      >
        <Button variant="destructive" data-erase @click="askErase">
          {{ $t('dashboard.settings.yourData.erase.action') }}
        </Button>
      </ActionRow>
    </RowGroup>
    <p v-if="notice" data-notice class="p-3 text-sm text-muted-foreground">{{ notice }}</p>
    <InlineNotice v-if="failure" tone="error" compact class="p-3">{{ failure }}</InlineNotice>
  </PanelCard>

  <ConfirmDialog
    v-model:open="eraseOpen"
    :title="$t('dashboard.settings.yourData.erase.confirmTitle')"
    :description="$t('dashboard.settings.yourData.erase.confirmDescription')"
    :consequences="consequences"
    :action="$t('dashboard.settings.yourData.erase.confirmAction')"
    :pending="erase.isPending.value"
    @confirm="confirmErase"
  />
  <ConfirmDialog
    v-model:open="optOutOpen"
    :title="$t('dashboard.settings.yourData.optOut.confirmTitle')"
    :description="$t('dashboard.settings.yourData.optOut.confirmDescription')"
    :action="$t('dashboard.settings.yourData.optOut.confirmAction')"
    :pending="optOut.isPending.value"
    @confirm="confirmOptOut"
  >
    <ReachChoice v-model="reach" />
  </ConfirmDialog>
  <FormDialog
    v-model:open="optBackInOpen"
    :title="$t('dashboard.settings.yourData.optBackIn.confirmTitle')"
    :description="$t('dashboard.settings.yourData.optBackIn.confirmDescription')"
    :action="$t('dashboard.settings.yourData.optBackIn.action')"
    :pending="optBackIn.isPending.value"
    class="sm:max-w-115"
    @submit="confirmOptBackIn"
  >
    <ReachChoice v-model="reach" />
  </FormDialog>
</template>
