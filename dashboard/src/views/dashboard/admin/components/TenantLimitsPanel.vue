<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The live quota overrides of one tenant: add or change one (key, value, reason, optional expiry), clear one.
// Clearing reverts that key to normal tier resolution.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import Cross from '~icons/nnz/cross';

import {
  useClearTenantLimit,
  useSetTenantLimit,
  useTenantLimits,
} from '@/api/adminTenants';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import FormDialog from '@/components/layout/FormDialog.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import OptionSelect from '@/components/layout/OptionSelect.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { usePanelState } from '@/composables/usePanelState';
import { usePlatformCan } from '@/composables/usePlatformCan';
import { useTime } from '@/composables/useTime';
import { ensureWords } from '@/i18n';
import { errorText } from '@/lib/errors';
import { sortedByText } from '@/lib/order';
import {
  limitedResources,
  limitWords,
} from '@/views/dashboard/settings/resource-limits/limitedResources';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';

const props = defineProps<{ tenantId: string }>();

const { t } = useI18n();
const time = useTime();
const { can } = usePlatformCan();

const limits = useTenantLimits(() => props.tenantId);
const save = useSetTenantLimit();
const clear = useClearTenantLimit();
const state = usePanelState(limits, (rows) =>
  rows.length === 0);
const orderedLimits = computed(() => sortedByText(limits.data.value ?? [], (row) => row.limitKey));

void ensureWords(limitWords);

const limitChoices = computed(() => {
  const choices = limitedResources.map((value) => ({
    value,
    label: t(`dashboard.settings.resourceLimits.limits.names.${value}`),
  }));

  return sortedByText(choices, (choice) => choice.label);
});

const open = ref(false);
const key = ref('');
const value = ref('');
const reason = ref('');
const expires = ref('');
const error = ref('');

function begin(): void {
  key.value = '';
  value.value = '';
  reason.value = '';
  expires.value = '';
  error.value = '';
  open.value = true;
}

function submit(): void {
  const raw = String(value.value).trim();
  const number = Number(raw);

  // The fields say under themselves what is missing.
  if (key.value.trim() === '' || raw === '') return;

  save.mutate(
    {
      broadcasterId: props.tenantId,
      limitKey: key.value.trim(),
      limitValue: number,
      reason: reason.value.trim(),
      expiresAt: expires.value === ''
        ? null
        : new Date(expires.value).toISOString(),
    },
    {
      onSuccess: () => {
        open.value = false;
      },
      onError: (cause: Error) => {
        error.value = errorText(cause, t);
      },
    },
  );
}

// The limit the question is about. It keeps its key while the dialog closes, so the title never goes blank.
const clearing = ref('');
const askingClear = ref(false);

function askClear(limitKey: string): void {
  clearing.value = limitKey;
  askingClear.value = true;
}

function confirmClear(): void {
  clear.mutate(
    { broadcasterId: props.tenantId, limitKey: clearing.value },
    {
      onSuccess: () => {
        askingClear.value = false;
      },
    },
  );
}

function expiry(at: string | null | undefined): string {
  return at
    ? time.date(at)
    : t('dashboard.admin.tenants.limits.noExpiry');
}
</script>

<template>
  <PanelCard
    :title="t('dashboard.admin.tenants.limits.title')"
    :description="t('dashboard.admin.tenants.limits.description')"
    :state="state"
    :error="limits.error.value"
    :empty-text="t('dashboard.admin.tenants.limits.empty')"
    :error-text="t('dashboard.admin.tenants.limits.error')"
    @retry="limits.refetch()"
  >
    <template #actions>
      <Button v-if="can('tenant:quota:manage')" variant="outline" size="sm" @click="begin">
        {{ t('dashboard.admin.tenants.limits.add') }}
      </Button>
    </template>
    <RowGroup>
      <SummaryRow
        v-for="row in orderedLimits"
        :key="row.id"
        data-limit-row
        :title="`${row.limitKey} ${row.limitValue}`"
        :detail="`${row.reason} ${expiry(row.expiresAt)}`"
      >
        <template v-if="can('tenant:quota:manage')" #trailing>
          <Button
            variant="ghost"
            size="icon"
            :data-clear-limit="row.limitKey"
            :aria-label="t('dashboard.admin.tenants.limits.clear', { key: row.limitKey })"
            :disabled="clear.isPending.value"
            @click="askClear(row.limitKey)"
          >
            <Cross class="size-5" aria-hidden="true" />
          </Button>
        </template>
      </SummaryRow>
    </RowGroup>
  </PanelCard>
  <ConfirmDialog
    v-model:open="askingClear"
    :title="t('dashboard.admin.tenants.limits.clear', { key: clearing })"
    :consequences="[t('dashboard.admin.tenants.limits.clearConsequence')]"
    :action="t('dashboard.admin.tenants.limits.clearAction')"
    :pending="clear.isPending.value"
    @confirm="confirmClear"
  />
  <FormDialog
    v-model:open="open"
    :title="t('dashboard.admin.tenants.limits.dialogTitle')"
    :description="t('dashboard.admin.tenants.limits.dialogDescription')"
    :action="t('dashboard.admin.tenants.limits.save')"
    :pending="save.isPending.value"
    :error="error"
    @submit="submit"
  >
    <Field :error="key === '' ? t('dashboard.admin.tenants.limits.invalid') : undefined">
      <FieldLabel for="limit-key">{{ t('dashboard.admin.tenants.limits.key') }}</FieldLabel>
      <OptionSelect
        id="limit-key"
        v-model="key"
        data-limit-key
        :options="limitChoices"
        :placeholder="t('dashboard.admin.tenants.limits.choose')"
      />
    </Field>
    <Field>
      <FieldLabel for="limit-value">{{ t('dashboard.admin.tenants.limits.value') }}</FieldLabel>
      <NumberInput
        id="limit-value"
        v-model="value"
        data-limit-value
        as-text
        required
      />
    </Field>
    <Field>
      <FieldLabel for="limit-reason">{{ t('dashboard.admin.tenants.limits.reason') }}</FieldLabel>
      <Input id="limit-reason" v-model="reason" data-limit-reason />
    </Field>
    <Field>
      <FieldLabel for="limit-expires">{{ t('dashboard.admin.tenants.limits.expires') }}</FieldLabel>
      <Input id="limit-expires" v-model="expires" type="datetime-local" />
    </Field>
  </FormDialog>
</template>
