<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open flag beside the list. Save first counts the channels the change reaches, and sends it only after the
// confirm. A flag whose reach cannot be counted is not saved.
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useFlagBlastRadius,
  useSaveAdminFeatureFlag,
  type FeatureFlag,
  type FeatureFlagBlastRadius,
} from '@/api/adminFeatureFlags';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import ResourceEditor from '@/components/layout/ResourceEditor.vue';
import { useEditorForm } from '@/composables/useEditorForm';
import { usePlatformCan } from '@/composables/usePlatformCan';

import FeatureFlagFields from './FeatureFlagFields.vue';
import FeatureFlagOverrides from './FeatureFlagOverrides.vue';
import { flagForm, flagRequest, isRolloutValid, type FlagForm } from './featureFlagForm';

const props = defineProps<{ flag: FeatureFlag }>();

const { t } = useI18n();
const { can } = usePlatformCan();
const save = useSaveAdminFeatureFlag();
const blast = useFlagBlastRadius();

const confirmOpen = ref(false);
const reach = ref<string[]>([]);

const { form, failure, dirtyCount, attempt, submit, discard } = useEditorForm<FlagForm>({
  saved: () => flagForm(props.flag),
  send: async (draft) => {
    await save.mutateAsync(flagRequest(draft));
  },
});

function reachLines({ tenantsAffected, sampleChannelNames }: FeatureFlagBlastRadius): string[] {
  const count = t('dashboard.admin.featureFlags.blastCount', { count: Number(tenantsAffected) });
  const names = sampleChannelNames.join(', ');

  return names === ''
    ? [count]
    : [count, t('dashboard.admin.featureFlags.blastNames', { names })];
}

async function review(): Promise<void> {
  // The field itself says what is wrong.
  if (!isRolloutValid(form.value)) return;

  await attempt(async () => {
    const radius = await blast.mutateAsync(flagRequest(form.value));

    reach.value = reachLines(radius);
    confirmOpen.value = true;
  });
}

async function confirm(): Promise<void> {
  await submit();
  confirmOpen.value = false;
}
</script>

<template>
  <ResourceEditor
    data-flag-editor
    :title="flag.key"
    :writable="can('featureflag:write')"
    :deletable="false"
    :dirty-count="dirtyCount"
    :saving="save.isPending.value || blast.isPending.value"
    :failure="failure"
    @save="review"
    @discard="discard"
  >
    <FeatureFlagFields v-model:form="form" saved />
    <template #after>
      <FeatureFlagOverrides :flag-key="flag.key" />
    </template>
  </ResourceEditor>
  <ConfirmDialog
    v-model:open="confirmOpen"
    :title="$t('dashboard.admin.featureFlags.confirmTitle')"
    :consequences="reach"
    :action="$t('dashboard.admin.featureFlags.confirm')"
    :pending="save.isPending.value"
    @confirm="confirm"
  />
</template>
