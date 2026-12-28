<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<!--
  The character budgets and the fallback order. They are one draft: nothing can be saved before the stored
  budgets are read, and a later read keeps what somebody typed.
-->
<script setup lang="ts">
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { useTtsConfig } from '@/api/tts';
import { useSaveTtsBudgets, useTtsOptions, type TtsBudgetChange } from '@/api/ttsRules';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { errorToast } from '@/composables/useActionToast';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useOffReason } from '@/composables/useOffReason';
import { useProviderName } from '@/composables/useProviderName';
import { usePanelState } from '@/composables/usePanelState';
import { useSettingsDraft } from '@/composables/useSettingsDraft';
import { useTouched } from '@/composables/useTouched';

type BudgetDraft = {
  budgets: TtsBudgetChange['providerBudgets'];
  fallback: string[];
};

const { t } = useI18n();
const providerName = useProviderName();
const { channelId } = useCurrentChannel();
const { saveOff } = useOffReason();
const { check } = useTouched();
const config = useTtsConfig(channelId);
const options = useTtsOptions(channelId);
const save = useSaveTtsBudgets(channelId);
const { can } = useCan();
const writable = computed(() => can('tts:config:write'));
const state = usePanelState(config, (data) =>
  data === null);

const storedBudgets = computed<BudgetDraft | null>(() => {
  const stored = config.data.value;

  if (!stored)
    return null;

  return {
    budgets: (stored.providerBudgets ?? []).map((budget) => ({
      provider: budget.provider,
      monthlyCharacters: Number(budget.monthlyCharacters),
      shares: budget.shares.filter((share) => share.name !== 'default').map((share) => ({
        name: share.name, monthlyCharacters: Number(share.monthlyCharacters),
      })),
    })),
    fallback: [...(stored.fallbackProviders ?? [])],
  };
});

function isValid(form: BudgetDraft): boolean {
  return form.budgets.every((budget) =>
    Number.isInteger(budget.monthlyCharacters) && budget.monthlyCharacters > 0 &&
    budget.shares.every((share) => share.name.trim() !== '' && share.name !== 'default' &&
      Number.isInteger(share.monthlyCharacters) && share.monthlyCharacters > 0) &&
      new Set(budget.shares.map((share) => share.name)).size === budget.shares.length &&
        budget.shares.reduce((sum, share) => sum + share.monthlyCharacters, 0) <=
        budget.monthlyCharacters);
}

const budgetDraft = useSettingsDraft<BudgetDraft | null>({
  saved: () => storedBudgets.value,
  writable: () => writable.value,
  canSend: isValid,
  send: async (draft) => {
    await save.mutateAsync({ providerBudgets: draft.budgets, fallbackProviders: draft.fallback });
  },
  refused: (error) => errorToast({ what: t('dashboard.tts.budget.saveFailed'), error }),
});

const invalid = computed<boolean>(() => {
  const form = budgetDraft.draft.value;

  return form !== null && !isValid(form);
});
const budgets = computed(() => budgetDraft.draft.value?.budgets ?? []);
const fallback = computed(() => budgetDraft.draft.value?.fallback ?? []);
const availableProviders = computed(() => (options.data.value?.providers ?? [])
  .filter((provider) => !budgets.value.some((budget) => budget.provider === provider)));
const availableFallback = computed(() => (options.data.value?.providers ?? [])
  .filter((provider) => !fallback.value.includes(provider)));

function defaultShare(budget: TtsBudgetChange['providerBudgets'][number]): number {
  return budget.monthlyCharacters -
    budget.shares.reduce((sum, share) => sum + share.monthlyCharacters, 0);
}

function sharesProblem(budget: TtsBudgetChange['providerBudgets'][number]): string | undefined {
  return defaultShare(budget) < 0
    ? t('dashboard.tts.budget.sharesTooHigh')
    : undefined;
}

function nameProblem(
  budget: TtsBudgetChange['providerBudgets'][number],
  name: string,
): string | undefined {
  const uses = budget.shares.filter((share) => share.name === name).length;
  const taken = name === 'default' || (name !== '' && uses > 1);

  return taken
    ? t('dashboard.tts.budget.shareNameTaken')
    : undefined;
}

function providerUsage(provider: string) {
  return config.data.value?.providerBudgets?.find((row) => row.provider === provider);
}

function shareUsage(provider: string, share: string) {
  return providerUsage(provider)?.shares.find((row) => row.name === share);
}

function move(index: number, direction: number): void {
  const next = index + direction;

  if (next < 0 || next >= fallback.value.length) return;

  const [provider] = fallback.value.splice(index, 1);

  if (provider === undefined) return;

  fallback.value.splice(next, 0, provider);
}

async function submit(): Promise<void> {
  if (!check()) return;

  if (await budgetDraft.submit()) {
    toast.success(t('dashboard.tts.budget.saved'));
  }
}
</script>

<template>
  <PanelCard
    data-view="tts-budgets"
    pad
    :title="$t('dashboard.tts.budget.title')"
    :description="$t('dashboard.tts.budget.description')"
    :state="state"
    :empty-text="$t('dashboard.tts.settings.error')"
    :error-text="$t('dashboard.tts.settings.error')"
    :error="config.error.value"
    @retry="config.refetch()"
  >
    <form id="tts-budget-form" class="flex flex-col gap-6" @submit.prevent="submit">
      <div v-for="(budget, index) in budgets" :key="budget.provider" class="flex flex-col gap-3 border-b pb-4">
        <div class="flex items-center justify-between gap-2">
          <h3 class="font-medium">{{ providerName(budget.provider) }}</h3>
          <Button type="button" variant="ghost" @click="budgets.splice(index, 1)">
            {{ $t('dashboard.tts.budget.remove') }}
          </Button>
        </div>
        <Field :error="sharesProblem(budget)">
          <FieldLabel :for="`budget-${budget.provider}`">{{ $t('dashboard.tts.budget.monthly') }}</FieldLabel>
          <NumberInput :id="`budget-${budget.provider}`"
                       v-model="budget.monthlyCharacters"
                       :min="1"
                       class="w-40"
          />
          <FieldInfo>{{ $t('dashboard.tts.budget.usage', {
            used: providerUsage(budget.provider)?.used ?? 0,
            left: providerUsage(budget.provider)?.remaining ?? budget.monthlyCharacters,
          }) }}</FieldInfo>
        </Field>
        <div class="text-sm">{{ $t('dashboard.tts.budget.defaultShare', { count: defaultShare(budget) }) }}</div>
        <FieldInfo>{{ $t('dashboard.tts.budget.usage', {
          used: shareUsage(budget.provider, 'default')?.used ?? 0,
          left: shareUsage(budget.provider, 'default')?.remaining ?? defaultShare(budget),
        }) }}</FieldInfo>
        <div v-for="(share, shareIndex) in budget.shares" :key="shareIndex" class="flex flex-wrap items-end gap-2">
          <Field class="w-36" :error="nameProblem(budget, share.name)">
            <FieldLabel :for="`share-${budget.provider}-${shareIndex}`">{{ $t('dashboard.tts.budget.shareName') }}</FieldLabel>
            <Input :id="`share-${budget.provider}-${shareIndex}`" v-model="share.name" required />
          </Field>
          <Field class="w-36">
            <FieldLabel :for="`share-amount-${budget.provider}-${shareIndex}`">{{ $t('dashboard.tts.budget.monthly') }}</FieldLabel>
            <NumberInput :id="`share-amount-${budget.provider}-${shareIndex}`" v-model="share.monthlyCharacters" :min="1" />
          </Field>
          <FieldInfo>{{ $t('dashboard.tts.budget.usage', {
            used: shareUsage(budget.provider, share.name)?.used ?? 0,
            left: shareUsage(budget.provider, share.name)?.remaining ?? share.monthlyCharacters,
          }) }}</FieldInfo>
          <Button type="button" variant="ghost" @click="budget.shares.splice(shareIndex, 1)">
            {{ $t('dashboard.tts.budget.remove') }}
          </Button>
        </div>
        <Button type="button" variant="outline" class="self-start" @click="budget.shares.push({ name: '', monthlyCharacters: 1 })">
          {{ $t('dashboard.tts.budget.addShare') }}
        </Button>
      </div>
      <div class="flex flex-wrap gap-2">
        <Button v-for="provider in availableProviders"
                :key="provider"
                type="button"
                variant="outline"
                @click="budgets.push({ provider, monthlyCharacters: 0, shares: [] })"
        >
          {{ $t('dashboard.tts.budget.addProvider', { provider }) }}
        </Button>
      </div>
      <div class="flex flex-col gap-2">
        <h3 class="font-medium">{{ $t('dashboard.tts.budget.fallback') }}</h3>
        <FieldInfo>{{ $t('dashboard.tts.budget.fallbackHint') }}</FieldInfo>
        <div v-for="(provider, index) in fallback" :key="provider" class="flex items-center gap-2 text-sm">
          <span class="min-w-24">{{ $t('dashboard.tts.budget.position', {
            position: index + 1, provider,
          }) }}</span>
          <Button type="button" variant="outline" :disabled="index === 0" @click="move(index, -1)">
            {{ $t('dashboard.tts.budget.up') }}
          </Button>
          <Button type="button" variant="outline" :disabled="index === fallback.length - 1" @click="move(index, 1)">
            {{ $t('dashboard.tts.budget.down') }}
          </Button>
          <Button type="button" variant="ghost" @click="fallback.splice(index, 1)">
            {{ $t('dashboard.tts.budget.remove') }}
          </Button>
        </div>
        <div class="flex flex-wrap gap-2">
          <Button v-for="provider in availableFallback"
                  :key="provider"
                  type="button"
                  variant="outline"
                  @click="fallback.push(provider)"
          >
            {{ $t('dashboard.tts.budget.addFallback', { provider }) }}
          </Button>
        </div>
      </div>
    </form>
    <template v-if="state === 'ready' && writable" #footer>
      <EditorFooter
        form="tts-budget-form"
        :dirty="budgetDraft.dirty.value"
        :save-reason="saveOff({ dirty: budgetDraft.dirty.value, invalid })"
        :saving="save.isPending.value"
        @discard="budgetDraft.discard"
      />
    </template>
  </PanelCard>
</template>
