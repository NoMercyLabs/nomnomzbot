<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Tiers: edit a tier after the server counts the channels the edit reaches, or author a new one.
// Saving always reads the preview first and sends the counted number back, so a stale edit is refused.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useBillingTiers,
  useCreateTier,
  useSaveTier,
  useTierPreview,
  type BillingTier,
  type TierChangePreview,
} from '@/api/adminBilling';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import FormDialog from '@/components/layout/FormDialog.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { merge } from '@/lib/array';
import { centsAsMoney } from '@/lib/money';
import { usePanelState } from '@/composables/usePanelState';
import { usePlatformCan } from '@/composables/usePlatformCan';
import { useSaveFailure } from '@/composables/useSaveFailure';

import {
  limitChanges,
  limitRows,
  limitsOf,
  NO_LIMIT,
  wholeNumber,
  type LimitChange,
  type LimitRow,
} from './tierForm';
import TierLimitRows from './TierLimitRows.vue';
import { useLimitName } from './useLimitName';

const { t, n, locale } = useI18n();
const { can } = usePlatformCan();
const { limitName } = useLimitName();
const { failure, clear, attempt } = useSaveFailure();

const tiers = useBillingTiers();
const rows = computed<BillingTier[]>(() => tiers.data.value ?? []);
const state = usePanelState(tiers, (list) =>
  list.length === 0);

const preview = useTierPreview();
const save = useSaveTier();
const create = useCreateTier();

const formOpen = ref(false);
const confirmOpen = ref(false);
const editing = ref<BillingTier | null>(null);
const counted = ref<TierChangePreview | null>(null);

// The tier as the list held it when the question opened: a save reloads the list before the question closes.
const before = ref<BillingTier | null>(null);

const key = ref('');
const displayName = ref('');
const priceCents = ref<string | number>('0');
const limits = ref<LimitRow[]>([]);
const isPublic = ref(true);

// The typed numbers as the server takes them, or null while one of them is empty or wrong.
const numbers = computed(() => {
  const price = wholeNumber(priceCents.value, 0);
  const sentLimits = limitsOf(limits.value);

  return price === null || sentLimits === null
    ? null
    : { priceCents: price, limits: sentLimits };
});

function openForm(tier: BillingTier | null): void {
  editing.value = tier;
  key.value = tier?.key ?? '';
  displayName.value = tier?.displayName ?? '';
  priceCents.value = String(tier?.priceCents ?? 0);
  limits.value = limitRows(tier?.limits ?? []);
  isPublic.value = tier?.isPublic ?? true;
  clear();
  formOpen.value = true;
}

const nextSort = computed<number>(() => {
  const orders = rows.value.map((tier) => Number(tier.sortOrder));

  return Math.max(0, ...orders) + 1;
});
const currency = computed<string>(() => rows.value[0]?.currency ?? 'USD');

async function submit(): Promise<void> {
  const sent = numbers.value;
  const tier = editing.value;

  if (sent === null) return;

  if (tier === null) {
    const made = await attempt(() =>
      create.mutateAsync({
        ...sent,
        key: key.value,
        displayName: displayName.value,
        currency: currency.value,
        allowsCustomBotName: false,
        prioritySupport: false,
        isPublic: isPublic.value,
        sortOrder: nextSort.value,
      }));

    if (made) {
      formOpen.value = false;
    }

    return;
  }

  const read = await attempt(async () => {
    counted.value = await preview.mutateAsync(tier.id);
  });

  if (!read) return;

  before.value = rows.value.find((row) => row.id === tier.id) ?? tier;
  confirmOpen.value = true;
}

// The question shows a refusal itself and stays open.
function confirmSave(): void {
  const sent = numbers.value;
  const tier = editing.value;

  if (sent === null || tier === null || counted.value === null) return;

  const body = {
    ...sent,
    displayName: displayName.value,
    currency: tier.currency,
    allowsCustomBotName: tier.allowsCustomBotName,
    prioritySupport: tier.prioritySupport,
    isPublic: isPublic.value,
    sortOrder: tier.sortOrder,
    confirmedAffectedTenantCount: counted.value.affectedTenantCount,
  };

  save.mutate({ tierId: tier.id, body }, {
    onSuccess: () => {
      confirmOpen.value = false;
      formOpen.value = false;
    },
  });
}

const changes = computed(() =>
  before.value === null || numbers.value === null
    ? [] as const satisfies readonly LimitChange[]
    : limitChanges(before.value.limits, numbers.value.limits));
const removesLimit = computed<boolean>(() => changes.value.some((change) => change.kind === 'removed'));

function limitValue(value: number): string {
  return value === NO_LIMIT
    ? t('dashboard.admin.billing.tiers.noLimit')
    : n(value);
}

function changeLine(change: LimitChange): string {
  const name = limitName(change.limitKey);

  switch (change.kind) {
    case 'added':
      return t('dashboard.admin.billing.tiers.limitAdded', { name, to: limitValue(change.to) });

    case 'changed': {
      const from = limitValue(change.from);

      return t('dashboard.admin.billing.tiers.limitChanged', {
        name,
        from,
        to: limitValue(change.to),
      });
    }

    case 'removed':
      return t('dashboard.admin.billing.tiers.limitRemoved', { name, from: limitValue(change.from) });
  }
}

const priceLines = computed<string[]>(() => {
  const old = before.value;
  const sent = numbers.value;

  if (old === null || sent === null || Number(old.priceCents) === sent.priceCents)
    return [];

  const from = centsAsMoney(old.priceCents, old.currency, locale.value);
  const to = centsAsMoney(sent.priceCents, old.currency, locale.value);

  return [t('dashboard.admin.billing.priceChange', { from, to })];
});

const consequences = computed<readonly string[]>(() => {
  const count = Number(counted.value?.affectedTenantCount ?? 0);
  const changeLines = changes.value.map(changeLine);
  const affected = t('dashboard.admin.billing.tiers.affected', { count });
  const channels = counted.value?.sampleChannelNames ?? [];

  return merge(priceLines.value, changeLines, [affected], channels);
});
</script>

<template>
  <PanelCard
    tier="lead"
    :title="t('dashboard.admin.billing.tiers.title')"
    :state="state"
    :error="tiers.error.value"
    :empty-text="t('dashboard.admin.billing.tiers.empty')"
    :error-text="t('dashboard.admin.billing.tiers.error')"
    @retry="tiers.refetch()"
  >
    <template #actions>
      <Button v-if="can('billing:write')" size="sm" data-tier-new @click="openForm(null)">
        {{ t("dashboard.admin.billing.tiers.new") }}
      </Button>
    </template>
    <RowGroup>
      <SummaryRow
        v-for="tier in rows"
        :key="tier.id"
        data-tier-row
        :title="tier.displayName"
        :detail="centsAsMoney(tier.priceCents, tier.currency, locale)"
      >
        <template #title>
          {{ tier.displayName }}
          <Badge v-if="!tier.isPublic" variant="secondary" class="ml-2">
            {{ t("dashboard.admin.billing.tiers.private") }}
          </Badge>
        </template>
        <template v-if="can('billing:write')" #trailing>
          <Button variant="outline"
                  size="sm"
                  data-tier-edit
                  @click="openForm(tier)"
          >
            {{ t("dashboard.admin.billing.tiers.edit") }}
          </Button>
        </template>
      </SummaryRow>
    </RowGroup>
  </PanelCard>
  <FormDialog
    v-if="can('billing:write')"
    v-model:open="formOpen"
    data-tier-form
    :title="t(editing === null ? 'dashboard.admin.billing.tiers.new' : 'dashboard.admin.billing.tiers.edit')"
    :action="t(editing === null ? 'dashboard.admin.billing.tiers.create' : 'dashboard.admin.billing.tiers.continue')"
    :pending="preview.isPending.value || create.isPending.value"
    :error="failure"
    @submit="submit"
  >
    <Field v-if="editing === null">
      <FieldLabel for="tier-key">{{ t('dashboard.admin.billing.tiers.key') }}</FieldLabel>
      <Input id="tier-key" v-model="key" required />
    </Field>
    <Field>
      <FieldLabel for="tier-name">{{ t('dashboard.admin.billing.tiers.name') }}</FieldLabel>
      <Input id="tier-name" v-model="displayName" required data-tier-name />
    </Field>
    <Field>
      <FieldLabel for="tier-price">{{ t('dashboard.admin.billing.tiers.priceCents') }}</FieldLabel>
      <NumberInput
        id="tier-price"
        v-model="priceCents"
        data-tier-price
        class="w-28!"
        :min="0"
      />
    </Field>
    <TierLimitRows v-model="limits" />
    <LabeledSwitch v-model="isPublic" data-tier-public :label="t('dashboard.admin.billing.tiers.public')" />
  </FormDialog>
  <ConfirmDialog
    v-model:open="confirmOpen"
    :tone="removesLimit ? 'destructive' : 'default'"
    :title="t('dashboard.admin.billing.tiers.confirmTitle')"
    :consequences="consequences"
    :action="t('dashboard.admin.billing.tiers.save')"
    :pending="save.isPending.value"
    @confirm="confirmSave"
  />
</template>
