<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The plan this channel is on: its name, its state, its dates and what it includes. A plan that is set to
// end offers Keep my plan as the one main action; otherwise the payment page and the cancel stay quiet.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import CreditCard from '~icons/nnz/credit-card-front';

import {
  tierNameOf,
  useBillingTiers,
  useCancelPlan,
  useOpenBillingPortal,
  useResumePlan,
  useSubscription,
} from '@/api/billing';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import type { PanelState } from '@/composables/usePanelState';
import StatusBadge, { type StatusTone } from '@/components/layout/StatusBadge.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { lookup, merge } from '@/lib/array';
import { errorText } from '@/lib/errors';
import { humanize } from '@/lib/text';

const { t, te, d } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();

const subscription = useSubscription(channelId);
const tiers = useBillingTiers(channelId);
const resume = useResumePlan(channelId);
const portal = useOpenBillingPortal(channelId);
const cancel = useCancelPlan(channelId);

const cancelOpen = ref(false);
const cancelNow = ref(false);
const reason = ref('');
const failure = ref('');

const plan = computed(() => subscription.data.value);
const planName = computed(
  () => tierNameOf(tiers.data.value, plan.value?.tierKey) ?? plan.value?.tierDisplayName,
);
const state = computed<PanelState>(() => {
  if (subscription.isError.value)
    return 'error';

  return subscription.isPending.value
    ? 'loading'
    : 'ready';
});

const tones = {
  active: 'ok',
  trialing: 'ok',
  past_due: 'bad',
  canceled: 'off',
  incomplete: 'off',
} as const satisfies Record<string, StatusTone>;

const tone = computed<StatusTone>(() => lookup(tones, plan.value?.status) ?? 'off');
const statusLabel = computed(() => {
  const key = `dashboard.settings.billing.status.${plan.value?.status ?? ''}`;

  return te(key)
    ? t(key)
    : humanize(plan.value?.status ?? '');
});

type DateRow = {
  id: string;
  label: string;
  value: string;
};

function dateRow(id: string, label: string, value: string | null | undefined): DateRow[] {
  if (value === undefined || value === null)
    return [];

  return [{
    id,
    label: t(label),
    value: d(new Date(value), { dateStyle: 'medium' }),
  }];
}

const dates = computed(() => {
  const current = plan.value;

  if (current === undefined)
    return [] as const satisfies readonly DateRow[];

  const ends = current.cancelAtPeriodEnd || current.status === 'canceled';
  const periodLabel = ends
    ? 'dashboard.settings.billing.plan.endsOn'
    : 'dashboard.settings.billing.plan.renews';

  return merge(
    dateRow('period', periodLabel, current.currentPeriodEnd),
    dateRow('trial', 'dashboard.settings.billing.plan.trialEnds', current.trialEndsAt),
    dateRow('grace', 'dashboard.settings.billing.plan.graceEnds', current.gracePeriodEndsAt),
  );
});

const giftLine = computed(() => {
  const endsAt = plan.value?.giftEndsAt;

  if (!endsAt)
    return t('dashboard.settings.billing.plan.giftNoEnd');

  const date = d(new Date(endsAt), { dateStyle: 'medium' });

  return t('dashboard.settings.billing.plan.giftUntil', { date });
});

const manageable = computed(
  () => can('billing:manage') && plan.value !== undefined && !plan.value.isInviteOnlyGrant,
);
const cancellable = computed(() => manageable.value && plan.value?.status !== 'canceled');

function yesNo(value: boolean): string {
  return value
    ? t('dashboard.settings.billing.plan.yes')
    : t('dashboard.settings.billing.plan.no');
}

async function keepPlan(): Promise<void> {
  failure.value = '';

  try {
    await resume.mutateAsync();
  } catch (error) {
    failure.value = `${t('dashboard.settings.billing.plan.resumeFailed')} ${errorText(error, t)}`;
  }
}

async function openPayment(): Promise<void> {
  failure.value = '';

  try {
    window.location.assign(await portal.mutateAsync());
  } catch (error) {
    failure.value = `${t('dashboard.settings.billing.plan.paymentFailed')} ${errorText(error, t)}`;
  }
}

// A refused cancel leaves the question open with the reason on it, and keeps what was typed.
function confirmCancel(): void {
  failure.value = '';

  const request = {
    atPeriodEnd: !cancelNow.value,
    reason: reason.value.trim() === ''
      ? null
      : reason.value.trim(),
  };

  cancel.mutate(request, {
    onSuccess: () => {
      cancelOpen.value = false;
      cancelNow.value = false;
      reason.value = '';
    },
  });
}
</script>

<template>
  <PanelCard
    data-panel="plan"
    tier="lead"
    pad
    :title="$t('dashboard.settings.billing.plan.title')"
    :description="$t('dashboard.settings.billing.plan.description')"
    :state="state"
    :error-text="$t('dashboard.settings.billing.plan.error')"
    :error="subscription.error.value"
    @retry="subscription.refetch()"
  >
    <div v-if="plan" class="grid gap-3">
      <div class="flex flex-wrap items-center gap-3">
        <span data-plan="tier" class="text-lg font-semibold">{{ planName }}</span>
        <StatusBadge data-plan="status" :tone="tone" :label="statusLabel" />
      </div>
      <dl class="grid gap-2 text-sm">
        <!-- list-order: dates follow the life of the plan (period, trial, ...), a fixed sequence -->
        <div v-for="row in dates" :key="row.id" class="flex items-baseline justify-between gap-4">
          <dt class="text-muted-foreground">{{ row.label }}</dt>
          <dd :data-plan="row.id" class="font-medium">{{ row.value }}</dd>
        </div>
        <div class="flex items-baseline justify-between gap-4">
          <dt class="text-muted-foreground">{{ $t('dashboard.settings.billing.plan.customBotName') }}</dt>
          <dd data-plan="custom-bot-name" class="font-medium">{{ yesNo(plan.allowsCustomBotName) }}</dd>
        </div>
        <div class="flex items-baseline justify-between gap-4">
          <dt class="text-muted-foreground">{{ $t('dashboard.settings.billing.plan.prioritySupport') }}</dt>
          <dd data-plan="priority-support" class="font-medium">{{ yesNo(plan.prioritySupport) }}</dd>
        </div>
      </dl>
      <p v-if="plan.isGift" data-plan="gift" class="text-sm text-muted-foreground">
        {{ giftLine }}
      </p>
      <p
        v-if="plan.isInviteOnlyGrant && !plan.isGift"
        data-plan="invite-grant"
        class="text-sm text-muted-foreground"
      >
        {{ $t('dashboard.settings.billing.plan.inviteGrant') }}
      </p>
      <p v-else-if="plan.cancelAtPeriodEnd" data-plan="pending-cancel" class="text-sm text-muted-foreground">
        {{ $t('dashboard.settings.billing.plan.pendingCancel') }}
      </p>
      <InlineNotice v-if="failure" tone="error" compact>{{ failure }}</InlineNotice>
    </div>
    <template #footer>
      <div class="flex w-full flex-wrap items-center justify-between gap-2">
        <p data-restricted class="min-w-0 flex-1 basis-64 text-sm text-muted-foreground">
          {{ $t('dashboard.settings.billing.restricted') }}
        </p>
        <div v-if="plan && manageable && can('billing:manage')" class="flex flex-wrap items-center gap-2">
          <Button
            v-if="plan.cancelAtPeriodEnd"
            data-action="resume"
            size="sm"
            :loading="resume.isPending.value"
            @click="keepPlan"
          >
            {{ $t('dashboard.settings.billing.plan.resume') }}
          </Button>
          <Button
            data-action="payment"
            size="sm"
            variant="outline"
            :loading="portal.isPending.value"
            @click="openPayment"
          >
            <CreditCard class="size-5" />
            {{ $t('dashboard.settings.billing.plan.payment') }}
          </Button>
          <Button
            v-if="cancellable && !plan.cancelAtPeriodEnd"
            data-action="cancel"
            size="sm"
            variant="ghost"
            @click="cancelOpen = true"
          >
            {{ $t('dashboard.settings.billing.plan.cancel') }}
          </Button>
        </div>
      </div>
    </template>
  </PanelCard>

  <ConfirmDialog
    v-model:open="cancelOpen"
    :title="$t('dashboard.settings.billing.plan.cancelTitle')"
    :description="$t('dashboard.settings.billing.plan.cancelDescription')"
    :consequences="[
      $t('dashboard.settings.billing.plan.cancelLimits'),
      $t('dashboard.settings.billing.plan.cancelFeatures'),
      $t('dashboard.settings.billing.plan.cancelKeep'),
    ]"
    :action="$t('dashboard.settings.billing.plan.cancel')"
    :pending="cancel.isPending.value"
    @confirm="confirmCancel"
  >
    <div class="grid gap-3">
      <LabeledSwitch
        v-if="can('billing:manage')"
        v-model="cancelNow"
        data-field="cancel-now"
        :label="$t('dashboard.settings.billing.plan.cancelNow')"
        :help="$t('dashboard.settings.billing.plan.cancelNowHelp')"
      />
      <Input
        v-model="reason"
        data-field="cancel-reason"
        :aria-label="$t('dashboard.settings.billing.plan.cancelReason')"
        :placeholder="$t('dashboard.settings.billing.plan.cancelReason')"
      />
    </div>
  </ConfirmDialog>
</template>
