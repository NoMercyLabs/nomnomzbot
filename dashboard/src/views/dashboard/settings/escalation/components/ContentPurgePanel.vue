<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Whether a timeout also takes the timed-out viewer's songs, speech lines, media and redemptions off the
// stream. A ban always does. This switch saves at once, apart from the escalation ladder's Save.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSaveViewerContentPurge, useViewerContentPurge } from '@/api/viewerContentPurge';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import { errorToast } from '@/composables/useActionToast';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

const { t } = useI18n();
const { channelId } = useCurrentChannel();

const setting = useViewerContentPurge(channelId);
const save = useSaveViewerContentPurge(channelId);

const purgeOnTimeout = computed<boolean>({
  get: () => setting.data.value?.purgeOnTimeout ?? false,
  set: (next) => {
    save.mutate(
      { purgeOnTimeout: next },
      {
        onError: (error: Error) =>
          errorToast({ what: t('dashboard.settings.escalation.contentPurge.saveError'), error }),
      },
    );
  },
});
</script>

<template>
  <PanelCard
    tier="quiet"
    pad
    data-group="content-purge"
    :title="$t('dashboard.settings.escalation.contentPurge.title')"
    :description="$t('dashboard.settings.escalation.contentPurge.description')"
    :state="setting.isError.value ? 'error' : 'ready'"
    :error-text="$t('dashboard.settings.escalation.contentPurge.loadError')"
    :error="setting.error.value"
    @retry="setting.refetch()"
  >
    <RowGroup>
      <SettingRow
        v-model="purgeOnTimeout"
        data-field="purgeOnTimeout"
        :disabled="setting.data.value === undefined || save.isPending.value"
        :title="$t('dashboard.settings.escalation.contentPurge.field.title')"
        :description="$t('dashboard.settings.escalation.contentPurge.field.help')"
        :hint="$t('dashboard.settings.escalation.defaultState', { state: $t('common.state.off') })"
      />
    </RowGroup>
  </PanelCard>
</template>
