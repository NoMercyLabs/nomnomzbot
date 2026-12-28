<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The setup details of one supporter source. A provider delivers its own way, so the dialog shows the
// delivery address (webhook sources) and never asks for a mode. A secret goes to the bot and is never shown
// again: the box is emptied after a save and only says whether one is stored. OAuth providers take a
// connected account instead of a secret. Save is the one primary action and stays off until something changed.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { useConnections } from '@/api/home';
import {
  isBrokenSource,
  supporterSources,
  useSaveSupporterConnection,
  useSupporterConnections,
  type SupporterSourceKey,
} from '@/api/supporters';
import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';
import FormDialog from '@/components/layout/FormDialog.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import { Field, FieldError, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectGroup,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useProviderName } from '@/composables/useProviderName';
import { errorText } from '@/lib/errors';

// The select cannot hold an empty value, so "no account" is this key and goes out as no grant.
const NO_GRANT = '__none';

const sourceKey = defineModel<SupporterSourceKey | null>('source', { required: true });

const { t } = useI18n();
const providerName = useProviderName();
const { channelId } = useCurrentChannel();
const connections = useSupporterConnections(channelId);
const integrations = useConnections(channelId);
const save = useSaveSupporterConnection(channelId);

const secret = ref('');
const grantId = ref(NO_GRANT);
const enabled = ref(true);

const saveFailure = computed<string | undefined>(() =>
  save.error.value
    ? `${t('dashboard.supporters.connections.saveFailed')} ${errorText(save.error.value, t)}`
    : undefined);

const definition = computed(() =>
  sourceKey.value === null
    ? null
    : supporterSources[sourceKey.value],
);

const name = computed<string>(() =>
  sourceKey.value === null
    ? ''
    : t(`dashboard.supporters.connections.sources.${sourceKey.value}`),
);

const stored = computed(() =>
  connections.data.value?.find((entry) => entry.sourceKey === sourceKey.value),
);

const grants = computed(() =>
  (integrations.data.value ?? []).filter(
    (entry) => entry.provider === sourceKey.value && entry.connected && entry.connectionId,
  ),
);

const title = computed<string>(() =>
  t(
    stored.value === undefined
      ? 'dashboard.supporters.connections.titleNew'
      : 'dashboard.supporters.connections.titleStored',
    { name: name.value },
  ),
);

const secretPlaceholder = computed<string>(() =>
  stored.value?.hasSecret
    ? t('dashboard.supporters.connections.secretStored')
    : t('dashboard.supporters.connections.secretNone'),
);

// The account this source already uses, when it is still connected.
const storedGrant = computed<string | null>(() => {
  const current = stored.value?.integrationConnectionId;

  return grants.value.some((grant) => grant.connectionId === current)
    ? (current ?? null)
    : null;
});

// The bot keeps the stored account when none is sent. A source that is not working sends it again, so
// Save tries that account anew.
const grantToSend = computed<string | null>(() => {
  if (definition.value?.oauth !== true || grantId.value === NO_GRANT)
    return null;

  const broken = stored.value !== undefined && isBrokenSource(stored.value);

  return broken || grantId.value !== storedGrant.value
    ? grantId.value
    : null;
});

const changed = computed<boolean>(
  () =>
    secret.value.trim() !== '' ||
    grantToSend.value !== null ||
    enabled.value !== (stored.value?.isEnabled ?? true),
);

// Opening a source fills the switch with what is stored; a new one starts at the default (on).
watch(
  sourceKey,
  () => {
    secret.value = '';
    enabled.value = stored.value?.isEnabled ?? true;
    save.reset();
  },
  { immediate: true },
);

// The accounts load on their own, so the pick follows the stored account when they arrive.
watch(
  [sourceKey, storedGrant],
  () => {
    grantId.value = storedGrant.value ?? NO_GRANT;
  },
  { immediate: true },
);

function close(open: boolean): void {
  if (!open) {
    sourceKey.value = null;
  }
}

function submit(): void {
  const current = definition.value;

  if (current === null || sourceKey.value === null) return;

  const typed = secret.value.trim();

  save.mutate(
    {
      sourceKey: sourceKey.value,
      connectionMode: current.mode,
      authSecret: current.oauth || typed === ''
        ? null
        : typed,
      integrationConnectionId: grantToSend.value,
      isEnabled: enabled.value,
    },
    {
      onSuccess: () => {
        secret.value = '';
        sourceKey.value = null;
        toast.success(t('dashboard.supporters.connections.saved'));
      },
    },
  );
}
</script>

<template>
  <FormDialog
    :open="sourceKey !== null"
    :title="title"
    :description="definition === null ? undefined : t(`dashboard.supporters.connections.mode.${definition.mode}`)"
    :action="t('dashboard.supporters.connections.save')"
    :pending="save.isPending.value"
    :disabled-reason="changed ? undefined : t('common.off.noChanges')"
    :error="saveFailure"
    data-view="supporter-source-dialog"
    @update:open="close"
    @submit="submit"
  >
    <template #header-action>
      <LabeledSwitch v-model="enabled" :label="t('dashboard.supporters.connections.enabled')" />
    </template>
    <Field v-if="stored?.endpointUrl">
      <FieldLabel for="supporter-endpoint">
        {{ t("dashboard.supporters.connections.endpoint") }}
        <FieldInfo>{{ t("dashboard.supporters.connections.endpointHelp") }}</FieldInfo>
      </FieldLabel>
      <div class="flex items-center gap-2">
        <Input
          id="supporter-endpoint"
          data-field="endpointUrl"
          :model-value="stored.endpointUrl"
          readonly
        />
        <CopyLinkButton :url="stored.endpointUrl" :label="t('common.copyLink')" icon-only />
      </div>
    </Field>
    <Field v-if="definition?.oauth">
      <FieldLabel for="supporter-grant">{{ t("dashboard.supporters.connections.grant") }}</FieldLabel>
      <Select v-model="grantId">
        <SelectTrigger id="supporter-grant" data-field="integrationConnectionId" class="w-full">
          <SelectValue />
        </SelectTrigger>
        <SelectContent position="popper">
          <SelectGroup>
            <SelectItem v-if="storedGrant === null" :value="NO_GRANT">
              {{ t("dashboard.supporters.connections.grantNone") }}
            </SelectItem>
            <SelectItem
              v-for="grant in grants"
              :key="grant.connectionId ?? ''"
              :value="grant.connectionId ?? ''"
            >
              {{ grant.accountName ?? providerName(grant.provider) }}
            </SelectItem>
          </SelectGroup>
        </SelectContent>
      </Select>
      <FieldError v-if="grants.length === 0">
        {{ t("dashboard.supporters.connections.noAccount", { name }) }}
      </FieldError>
    </Field>
    <Field v-else>
      <FieldLabel for="supporter-secret">
        {{ t("dashboard.supporters.connections.secret") }}
        <FieldInfo>{{ t("dashboard.supporters.connections.secretHelp") }}</FieldInfo>
      </FieldLabel>
      <Input
        id="supporter-secret"
        v-model="secret"
        data-field="authSecret"
        type="password"
        autocomplete="off"
        :placeholder="secretPlaceholder"
      />
    </Field>
  </FormDialog>
</template>
