<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channels that do not follow the open flag: each forces it on or off for that one channel.
import { computed, ref, useId } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import {
  useAdminFeatureFlagOverrides,
  useDeleteFlagOverride,
  useSetFlagOverride,
  type FeatureFlagOverride,
} from '@/api/adminFeatureFlags';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowEditDelete from '@/components/layout/RowEditDelete.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { usePlatformCan } from '@/composables/usePlatformCan';
import { useQuestion } from '@/composables/useQuestion';
import { useTime } from '@/composables/useTime';
import type { PersonChoice } from '@/lib/person';

import AdminChannelPicker from './AdminChannelPicker.vue';

const props = defineProps<{ flagKey: string }>();

const { t } = useI18n();
const { can } = usePlatformCan();
const time = useTime();
const base = useId();
const overrides = useAdminFeatureFlagOverrides();
const save = useSetFlagOverride();
const remove = useDeleteFlagOverride();

type OverrideSort = 'name' | 'updated';

const sort = useListSortControl<OverrideSort>('admin-flag-overrides', () => [
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'updated',
    label: t('listSort.keys.updated'),
    newestFirst: true,
  },
]);
const rows = computed<FeatureFlagOverride[]>(() =>
  sort.sorted(
    (overrides.data.value ?? []).filter((entry) => entry.flagKey === props.flagKey),
    (entry, key) => {
      switch (key) {
        case 'name':
          return entry.channelName;
        case 'updated':
          return Date.parse(entry.updatedAt);
      }
    },
  ));
const state = usePanelState(overrides, () =>
  rows.value.length === 0);

const channel = ref<PersonChoice | null>(null);
const enabled = ref(false);
const reason = ref('');
const expiresAt = ref('');

function empty(): void {
  channel.value = null;
  enabled.value = false;
  reason.value = '';
  expiresAt.value = '';
}

const askingSave = ref(false);
const {
  subject: removing,
  asking: askingRemove,
  ask: askRemove,
} = useQuestion<FeatureFlagOverride>();

// The override the picked channel already has on this flag; saving replaces it.
const replaced = computed(() =>
  rows.value.find((entry) => entry.broadcasterId === channel.value?.id));

const saveQuestion = computed<string>(() => {
  const words = {
    flag: props.flagKey,
    channel: channel.value?.label ?? '',
  };

  return enabled.value
    ? t('dashboard.admin.featureFlags.overrideOnTitle', words)
    : t('dashboard.admin.featureFlags.overrideOffTitle', words);
});

const saveConsequences = computed<string[]>(() => {
  const lasts = expiresAt.value === ''
    ? t('dashboard.admin.featureFlags.overrideLasts')
    : t('dashboard.admin.featureFlags.overrideExpires', { when: time.dateTime(expiresAt.value) });

  return replaced.value === undefined
    ? [lasts]
    : [lasts, t('dashboard.admin.featureFlags.overrideReplaces')];
});

// Both questions show a refusal themselves and stay open.
function confirmSave(): void {
  if (channel.value === null) return;

  const body = {
    isEnabled: enabled.value,
    reason: reason.value.trim() || null,
    expiresAt: expiresAt.value === ''
      ? null
      : new Date(expiresAt.value).toISOString(),
  };

  save.mutate(
    {
      flagKey: props.flagKey,
      broadcasterId: channel.value.id,
      body,
    },
    {
      onSuccess: () => {
        askingSave.value = false;
        toast.success(t('dashboard.admin.featureFlags.overrideSaved'));
        empty();
      },
    },
  );
}

function confirmRemove(): void {
  if (removing.value === null) return;

  const { flagKey, broadcasterId } = removing.value;

  remove.mutate({ flagKey, broadcasterId }, {
    onSuccess: () => {
      askingRemove.value = false;
      toast.success(t('dashboard.admin.featureFlags.overrideRemoved'));
    },
  });
}

function whenOf(entry: FeatureFlagOverride): string {
  return entry.expiresAt
    ? t('dashboard.admin.featureFlags.overrideExpires', { when: time.dateTime(entry.expiresAt) })
    : t('dashboard.admin.featureFlags.overrideNoExpiry');
}
</script>

<template>
  <PanelCard
    bare
    :title="$t('dashboard.admin.featureFlags.overridesTitle')"
    :state="state"
    :error="overrides.error.value"
    :empty-text="$t('dashboard.admin.featureFlags.overridesEmpty')"
    :error-text="$t('dashboard.admin.featureFlags.overridesError')"
    @retry="overrides.refetch()"
  >
    <div class="flex justify-end pb-2">
      <ListSort v-bind="sort.control.value" :row-count="rows.length" />
    </div>
    <RowGroup>
      <SummaryRow
        v-for="entry in rows"
        :key="entry.broadcasterId"
        data-override
        :title="entry.channelName"
        :detail="entry.reason ?? undefined"
        :meta="whenOf(entry)"
      >
        <template #end>
          <StatusBadge
            :tone="entry.isEnabled ? 'ok' : 'off'"
            :label="entry.isEnabled ? $t('dashboard.admin.featureFlags.overrideOn') : $t('dashboard.admin.featureFlags.overrideOff')"
          />
        </template>
        <template v-if="can('featureflag:write')" #trailing>
          <RowEditDelete
            :editable="false"
            :edit-label="$t('dashboard.admin.featureFlags.overrideDelete', { channel: entry.channelName })"
            :delete-label="$t('dashboard.admin.featureFlags.overrideDelete', { channel: entry.channelName })"
            @delete="askRemove(entry)"
          />
        </template>
      </SummaryRow>
    </RowGroup>
  </PanelCard>
  <form
    v-if="can('featureflag:write')"
    data-override-form
    class="grid gap-4"
    @submit.prevent="askingSave = channel !== null"
  >
    <Field>
      <FieldLabel :for="`${base}-channel`">
        {{ $t('dashboard.admin.featureFlags.overrideFields.channel') }}
      </FieldLabel>
      <AdminChannelPicker
        page="feature-flags"
        :input-id="`${base}-channel`"
        data-field="overrideChannel"
        :picked="channel"
        @pick="channel = $event"
      />
    </Field>
    <LabeledSwitch
      v-model="enabled"
      data-field="overrideEnabled"
      :label="$t('dashboard.admin.featureFlags.overrideFields.enabled')"
    />
    <Field>
      <FieldLabel :for="`${base}-reason`">
        {{ $t('dashboard.admin.featureFlags.overrideFields.reason') }}
      </FieldLabel>
      <Input :id="`${base}-reason`" v-model="reason" data-field="overrideReason" />
    </Field>
    <Field>
      <FieldLabel :for="`${base}-expires`">
        {{ $t('dashboard.admin.featureFlags.overrideFields.expiresAt') }}
      </FieldLabel>
      <Input
        :id="`${base}-expires`"
        v-model="expiresAt"
        type="datetime-local"
        data-field="overrideExpiresAt"
      />
    </Field>
    <Button
      type="submit"
      variant="outline"
      class="justify-self-start"
      data-override-save
      :loading="save.isPending.value"
      :disabled-reason="channel === null ? $t('common.off.pick') : undefined"
    >
      {{ $t('dashboard.admin.featureFlags.overrideSave') }}
    </Button>
  </form>
  <ConfirmDialog
    v-model:open="askingSave"
    tone="default"
    :title="saveQuestion"
    :consequences="saveConsequences"
    :action="$t('dashboard.admin.featureFlags.overrideSave')"
    :pending="save.isPending.value"
    @confirm="confirmSave"
  />
  <ConfirmDialog
    v-model:open="askingRemove"
    :title="$t('dashboard.admin.featureFlags.overrideRemoveTitle', { flag: flagKey, channel: removing?.channelName ?? '' })"
    :consequences="[$t('dashboard.admin.featureFlags.overrideRemoveConsequence')]"
    :action="$t('dashboard.admin.featureFlags.overrideRemoveAction')"
    :pending="remove.isPending.value"
    @confirm="confirmRemove"
  />
</template>
