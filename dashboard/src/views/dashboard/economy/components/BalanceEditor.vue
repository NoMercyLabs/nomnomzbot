<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open wallet beside the list: whose it is, what it holds, the freeze switch, and a change to the balance: a
// signed amount (negative takes currency away) with the reason that is written to the wallet's ledger.
import { computed, useId } from 'vue';
import { useI18n } from 'vue-i18n';

import { useAdjustAccount, useFreezeAccount, type CurrencyAccount } from '@/api/economy';
import DetailClose from '@/components/layout/DetailClose.vue';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import UserName from '@/components/layout/UserName.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useEditorForm } from '@/composables/useEditorForm';

type Adjustment = { amount: number | ''; reason: string };

const props = defineProps<{ account: CurrencyAccount }>();

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const adjust = useAdjustAccount(channelId);
const freeze = useFreezeAccount(channelId);
const id = useId();

const adjustable = computed<boolean>(() => can('economy:account:adjust'));

const { form, failure, dirtyCount, attempt, submit, discard } = useEditorForm<Adjustment>({
  saved: () => ({ amount: '', reason: '' }),
  problem: ({ amount, reason }) =>
    Number.isInteger(amount) && amount !== 0 && reason.trim() !== ''
      ? undefined
      : t('dashboard.economy.balances.dialog.invalid'),
  send: async ({ amount, reason }) => {
    await adjust.mutateAsync({
      viewerUserId: props.account.viewerUserId,
      amount: Number(amount),
      reason: reason.trim(),
    });

    discard();
  },
});

function toggle(): Promise<void> {
  const { viewerUserId, isFrozen } = props.account;

  return attempt(() => freeze.mutateAsync({ viewerUserId, frozen: !isFrozen }));
}
</script>

<template>
  <PanelCard data-account-editor tier="lead" pad :title="account.viewerDisplayName">
    <template #actions>
      <LabeledSwitch
        action="economy:account:freeze"
        :label="$t('dashboard.economy.balances.frozen')"
        :help="$t('dashboard.economy.balances.frozenHelp')"
        :model-value="account.isFrozen"
        @update:model-value="toggle"
      />
      <DetailClose />
    </template>
    <div class="grid gap-4">
      <p class="flex flex-wrap gap-x-3 text-sm text-muted-foreground">
        <UserName :user-id="account.viewerTwitchUserId" :name="account.viewerDisplayName" />
        <span>{{ $t('dashboard.economy.balances.dialog.description', { balance: $n(Number(account.balance)) }) }}</span>
      </p>
      <div v-if="adjustable" class="grid gap-4 md:grid-cols-2">
        <Field>
          <div class="flex items-center gap-1.5">
            <FieldLabel :for="`${id}-amount`">{{ $t('dashboard.economy.balances.dialog.amount') }}</FieldLabel>
            <FieldInfo>{{ $t('dashboard.economy.balances.dialog.amountHelp') }}</FieldInfo>
          </div>
          <NumberInput
            :id="`${id}-amount`"
            v-model="form.amount"
            optional
            data-account-adjust
            :aria-label="$t('dashboard.economy.balances.dialog.amount')"
          />
        </Field>
        <Field>
          <FieldLabel :for="`${id}-reason`">{{ $t('dashboard.economy.balances.dialog.reason') }}</FieldLabel>
          <Input
            :id="`${id}-reason`"
            v-model="form.reason"
            autocomplete="off"
            :aria-label="$t('dashboard.economy.balances.dialog.reason')"
          />
        </Field>
      </div>
      <InlineNotice v-if="failure" tone="error" compact>{{ failure }}</InlineNotice>
    </div>
    <template v-if="adjustable" #footer>
      <EditorFooter
        :discard-label="$t('resourceEditor.discard')"
        :save-label="$t('dashboard.economy.balances.dialog.save')"
        :can-save="dirtyCount > 0"
        :saving="adjust.isPending.value"
        @discard="discard"
        @save="submit"
      />
    </template>
  </PanelCard>
</template>
