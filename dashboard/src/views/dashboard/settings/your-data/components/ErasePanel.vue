<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Erase your data. It destroys it and cannot be undone: the bot counts what it would destroy first, and the dialog
// shows those counts before it asks.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useCurrentUser } from '@/api/auth';
import { fetchErasurePreview, useRequestErasure, type ErasurePreview } from '@/api/yourData';
import ActionRow from '@/components/layout/ActionRow.vue';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { Button } from '@/components/ui/button';
import { errorText } from '@/lib/errors';
import { humanize } from '@/lib/text';

const { t, te } = useI18n();
const erase = useRequestErasure();
const user = useCurrentUser();
// The sign-in name: the question names the account, and the person types it to confirm.
const account = computed(() => user.data.value?.username);

const eraseOpen = ref(false);
const counting = ref(false);
const consequences = ref<string[]>([]);
const failure = ref<string | undefined>(undefined);
const notice = ref<string | undefined>(undefined);

function categoryLabel(key: string): string {
  const path = `dashboard.settings.yourData.erase.category.${key}`;

  return te(path)
    ? t(path)
    : humanize(key);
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
  if (counting.value) return;

  counting.value = true;
  failure.value = undefined;
  notice.value = undefined;

  try {
    consequences.value = previewLines(await fetchErasurePreview());
    eraseOpen.value = true;
  } catch (error) {
    failure.value = errorText(error, t);
  } finally {
    counting.value = false;
  }
}

// A refused erasure leaves the question open with the reason on it.
function confirmErase(): void {
  erase.mutate(undefined, {
    onSuccess: () => {
      eraseOpen.value = false;
      notice.value = t('dashboard.settings.yourData.erase.requested');
    },
  });
}
</script>

<template>
  <PanelCard
    data-panel="erase"
    :title="$t('dashboard.settings.yourData.erase.title')"
    :description="$t('dashboard.settings.yourData.erase.description')"
  >
    <RowGroup>
      <ActionRow
        :title="$t('dashboard.settings.yourData.erase.rowTitle')"
        :description="$t('dashboard.settings.yourData.erase.rowDescription')"
      >
        <Button
          variant="destructive"
          data-erase
          :disabled-reason="account === undefined ? $t('common.off.waitForData') : undefined"
          :loading="counting"
          @click="askErase"
        >
          {{ $t('dashboard.settings.yourData.erase.action') }}
        </Button>
      </ActionRow>
    </RowGroup>
    <p v-if="notice" data-notice class="px-(--row-pad-x) py-3 text-sm text-muted-foreground">{{ notice }}</p>
    <InlineNotice v-if="failure" tone="error" compact class="px-(--row-pad-x) py-3">{{ failure }}</InlineNotice>
  </PanelCard>

  <ConfirmDialog
    v-model:open="eraseOpen"
    :title="$t('dashboard.settings.yourData.erase.confirmTitle', { name: account })"
    :description="$t('dashboard.settings.yourData.erase.confirmDescription', { name: account })"
    :consequences="consequences"
    :type-to-confirm="account"
    :type-label="$t('dashboard.settings.yourData.erase.typeLabel')"
    :action="$t('dashboard.settings.yourData.erase.confirmAction')"
    :pending="erase.isPending.value"
    @confirm="confirmErase"
  />
</template>
