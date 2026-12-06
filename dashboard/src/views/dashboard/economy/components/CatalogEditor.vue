<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open store item beside the list. Its switch saves at once; the fields are a draft that Save sends.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useUpdateCatalogItem, type CatalogItem, type CatalogItemChange } from '@/api/economy';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useEditorForm } from '@/composables/useEditorForm';

import { catalogChange, catalogForm, type CatalogForm } from '../economyForms';
import CatalogFields from './CatalogFields.vue';
import ResourceEditor from '@/components/layout/ResourceEditor.vue';

const props = defineProps<{ item: CatalogItem }>();

defineEmits<{ remove: [] }>();

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const update = useUpdateCatalogItem(channelId);
const writable = computed<boolean>(() => can('economy:catalog:update'));

const send = (change: CatalogItemChange): Promise<void> =>
  update.mutateAsync({ itemId: props.item.id, change });

const { form, failure, dirtyCount, attempt, submit, discard } = useEditorForm<CatalogForm>({
  saved: () => catalogForm(props.item),
  problem: (draft) =>
    draft.name.trim() === ''
      ? t('dashboard.economy.catalog.dialog.nameRequired')
      : undefined,
  send: (draft) => send(catalogChange(draft, props.item)),
});
</script>

<template>
  <ResourceEditor
    data-catalog-editor
    :title="item.name"
    :writable="writable"
    :deletable="can('economy:catalog:delete')"
    :dirty-count="dirtyCount"
    :saving="update.isPending.value"
    :failure="failure"
    :confirm-title="$t('dashboard.economy.catalog.confirmTitle', { name: item.name })"
    :confirm-description="$t('dashboard.economy.catalog.confirmBody')"
    :confirm-action="$t('dashboard.economy.catalog.confirmAction')"
    @save="submit"
    @discard="discard"
    @remove="$emit('remove')"
  >
    <template #actions>
      <LabeledSwitch
        action="economy:catalog:update"
        :label="$t('resourceEditor.enabled')"
        :help="$t('resourceEditor.enabledHelp')"
        :model-value="item.isEnabled"
        @update:model-value="attempt(() => send({ isEnabled: !item.isEnabled }))"
      />
    </template>
    <CatalogFields v-model:form="form" kind-locked :readonly="!writable" />
  </ResourceEditor>
</template>
