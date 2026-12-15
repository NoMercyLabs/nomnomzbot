<!--
  -----------------------------------------------------------------------------
   Copyright (c) NoMercy Labs.

   This file is part of NomNomzBot. You may use, change and share it for free,
   for any noncommercial purpose, under the PolyForm Noncommercial License
   1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
   See LICENSE for details, and TRADEMARKS.md for the name and logo.

   SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
  -----------------------------------------------------------------------------
-->
<script setup lang="ts">
// The platform trust and safety desk: review the automatic account actions, see accounts flagged across
// channels, and apply or lift a network-wide block. The bot audits every call with the operator's reason,
// so nothing loads or changes until one is stated. Other operators' changes arrive over the admin hub.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useApplyNetworkBlock,
  useBlockPreview,
  useCrossTenantSignals,
  useLiftNetworkBlock,
  useNetworkBlocks,
  useReviewDecision,
  useReviewQueue,
  REVIEW_TAKE,
  type NetworkBlock,
  type PreviewParams,
  type TrustSafetyReviewItem,
} from '@/api/adminTrustSafety';
import AdminPager from './components/AdminPager.vue';
import SupportPersonPicker from './components/SupportPersonPicker.vue';
import TrustBlockRow from './components/TrustBlockRow.vue';
import TrustReviewRow from './components/TrustReviewRow.vue';
import TrustSignalRow from './components/TrustSignalRow.vue';
import FormDialog from '@/components/layout/FormDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PageBody from '@/components/layout/PageBody.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { usePanelState } from '@/composables/usePanelState';
import { usePlatformCan } from '@/composables/usePlatformCan';
import { newestFirst } from '@/lib/order';
import type { SupportPerson } from '@/api/adminSupport';
import { Button } from '@/components/ui/button';
import { Field, FieldError, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';

type Step =
  | { kind: 'confirm' | 'overturn'; item: TrustSafetyReviewItem } |
  { kind: 'lift'; block: NetworkBlock } |
  { kind: 'apply' };

const { t } = useI18n();
const { can } = usePlatformCan();

const justification = ref('');
const targetPerson = ref<SupportPerson | null>(null);
const targetId = computed(() => targetPerson.value?.twitchUserId ?? '');
const reason = ref('');
const previewParams = ref<PreviewParams | null>(null);
const step = ref<Step | null>(null);
const failed = ref(false);

const canReview = computed(() => can('trust-safety:review'));
const canManageBlocks = computed(() => can('network:block:manage'));

const queuePage = ref(1);
const queue = useReviewQueue(justification, canReview, queuePage);
const queueRows = computed<TrustSafetyReviewItem[]>(() => queue.data.value?.data ?? []);
const queueTotal = computed(() => Number(queue.data.value?.total ?? 0));
const queuePages = computed(() => Math.max(1, Math.ceil(queueTotal.value / REVIEW_TAKE)));

// A new reason is a new read, so the queue starts again at its first page.
watch(justification, () => {
  queuePage.value = 1;
});

const signals = useCrossTenantSignals(justification, canReview);
// The signal seen in the most channels first, then the one with the most detections.
const signalRows = computed(() =>
  [...(signals.data.value ?? [])].sort((left, right) =>
    Number(right.tenantCount) - Number(left.tenantCount) ||
    Number(right.detectionCount) - Number(left.detectionCount)));
const blocks = useNetworkBlocks(justification, canManageBlocks);
// The newest block first.
const blockRows = computed(() =>
  [...(blocks.data.value ?? [])].sort(newestFirst((row) =>
    row.appliedAt)));
const preview = useBlockPreview(previewParams);

// A preview only counts for the exact target and reason it was run with; an edit afterwards drops it.
const previewCurrent = computed(
  () =>
    previewParams.value?.targetTwitchUserId === targetId.value.trim() &&
    previewParams.value.justification === justification.value,
);
const shownPreview = computed(() =>
  previewCurrent.value
    ? preview.data.value
    : null);
const previewFailed = computed(() => previewCurrent.value && preview.isError.value);
const tenantNames = computed(() => {
  const tenants = shownPreview.value?.tenants ?? [];

  return tenants.map((tenant) => tenant.channelName).join(', ');
});

const confirmReview = useReviewDecision('confirm');
const overturnReview = useReviewDecision('overturn');
const lift = useLiftNetworkBlock();
const apply = useApplyNetworkBlock();

const queueState = usePanelState(queue, (page) =>
  (page.data?.length ?? 0) === 0);
const signalState = usePanelState(signals, (rows) =>
  rows.length === 0);
const blockState = usePanelState(blocks, (rows) =>
  rows.length === 0);

const previewCount = computed(() => Number(shownPreview.value?.tenantCount ?? 0));
const pending = computed(
  () =>
    confirmReview.isPending.value ||
    overturnReview.isPending.value ||
    lift.isPending.value ||
    apply.isPending.value,
);

const titleKeys = {
  confirm: 'review.confirmTitle',
  overturn: 'review.overturnTitle',
  lift: 'blocks.liftTitle',
  apply: 'apply.dialogTitle',
} as const satisfies Record<Step['kind'], string>;

const actionKeys = {
  confirm: 'review.confirm',
  overturn: 'review.overturn',
  lift: 'blocks.liftAction',
  apply: 'apply.action',
} as const satisfies Record<Step['kind'], string>;

// The account the dialog acts on, so the operator never confirms a ban or unban on an unnamed target.
const targetName = computed<string>(() => {
  const current = step.value;

  if (current?.kind === 'lift')
    return current.block.targetDisplayName ?? current.block.targetTwitchUserId;

  if (current?.kind === 'apply')
    return shownPreview.value?.targetDisplayName ?? targetId.value.trim();

  if (current)
    return current.item.subjectDisplayName;

  return '';
});

const dialogTitle = computed<string>(() =>
  step.value
    ? t(`dashboard.admin.trustSafety.${titleKeys[step.value.kind]}`, { name: targetName.value })
    : '',
);

const dialogAction = computed<string>(() =>
  step.value
    ? t(`dashboard.admin.trustSafety.${actionKeys[step.value.kind]}`)
    : '',
);

// The consequence is shown before the operator confirms, built from what the bot says it will touch.
const consequence = computed<string>(() => {
  const current = step.value;

  if (current?.kind === 'overturn')
    return t('dashboard.admin.trustSafety.review.overturnConsequence', {
      preview: current.item.reversalPreview,
    });

  if (current?.kind === 'confirm')
    return t('dashboard.admin.trustSafety.review.confirmConsequence');

  if (current?.kind === 'lift')
    return t('dashboard.admin.trustSafety.blocks.liftConsequence', {
      count: Number(current.block.channelCount),
    });

  return t('dashboard.admin.trustSafety.apply.consequence', { count: previewCount.value });
});

function startPreview(): void {
  previewParams.value = {
    targetTwitchUserId: targetId.value.trim(),
    justification: justification.value,
  };
}

function close(): void {
  step.value = null;
  failed.value = false;
}

async function submit(): Promise<void> {
  const current = step.value;

  if (!current) return;

  try {
    await run(current);
    close();
  } catch {
    failed.value = true;
  }
}

function run(current: Step): Promise<void> {
  const reason_ = justification.value;

  if (current.kind === 'confirm')
    return confirmReview.mutateAsync({
      detectionId: current.item.detectionId,
      justification: reason_,
    });

  if (current.kind === 'overturn')
    return overturnReview.mutateAsync({
      detectionId: current.item.detectionId,
      justification: reason_,
    });

  if (current.kind === 'lift')
    return lift.mutateAsync({ blockId: current.block.id, justification: reason_ });

  return apply.mutateAsync({
    targetTwitchUserId: targetId.value.trim(),
    reason: reason.value,
    justification: reason_,
    confirmedTenantCount: previewCount.value,
  });
}
</script>

<template>
  <PageHeader
    :title="$t('dashboard.admin.trustSafety.title')"
    :crumb="$t('dashboard.admin.crumb')"
  />
  <PageBody data-page-body>
    <Field data-page-inset>
      <FieldLabel for="ts-justification">
        {{ $t("dashboard.admin.trustSafety.justification.label") }}
        <FieldInfo>{{ $t("dashboard.admin.trustSafety.justification.hint") }}</FieldInfo>
      </FieldLabel>
      <Input
        id="ts-justification"
        v-model="justification"
        data-justification
        :placeholder="$t('dashboard.admin.trustSafety.justification.placeholder')"
      />
    </Field>

    <div data-trust-grid class="grid min-w-0 gap-3 lg:grid-cols-2">
      <PanelCard
        v-if="canReview"
        tier="lead"
        :title="$t('dashboard.admin.trustSafety.review.title')"
        :description="$t('dashboard.admin.trustSafety.review.description')"
        :state="justification.trim() ? queueState : 'empty'"
        :empty-text="
          justification.trim()
            ? $t('dashboard.admin.trustSafety.review.empty')
            : $t('dashboard.admin.trustSafety.idle')
        "
        :error-text="$t('dashboard.admin.trustSafety.error')"
        @retry="queue.refetch()"
      >
        <RowGroup>
          <!-- list-order: the server pages the review queue in the order cases need review -->
          <TrustReviewRow
            v-for="item in queueRows"
            :key="item.detectionId"
            :item="item"
            :can-review="canReview"
            @confirm="step = { kind: 'confirm', item }"
            @overturn="step = { kind: 'overturn', item }"
          />
        </RowGroup>
        <template v-if="queuePages > 1" #footer>
          <AdminPager
            :page="queuePage"
            :pages="queuePages"
            @previous="queuePage -= 1"
            @next="queuePage += 1"
          />
        </template>
      </PanelCard>

      <div class="flex min-w-0 flex-col gap-3">
        <PanelCard
          v-if="canReview"
          :title="$t('dashboard.admin.trustSafety.signals.title')"
          :description="$t('dashboard.admin.trustSafety.signals.description')"
          :state="justification.trim() ? signalState : 'empty'"
          :empty-text="
            justification.trim()
              ? $t('dashboard.admin.trustSafety.signals.empty')
              : $t('dashboard.admin.trustSafety.idle')
          "
          :error-text="$t('dashboard.admin.trustSafety.error')"
          @retry="signals.refetch()"
        >
          <RowGroup>
            <TrustSignalRow
              v-for="signal in signalRows"
              :key="signal.provider + signal.subjectPlatformUserId"
              :signal="signal"
            />
          </RowGroup>
        </PanelCard>

        <PanelCard
          v-if="canManageBlocks"
          :title="$t('dashboard.admin.trustSafety.blocks.title')"
          :description="$t('dashboard.admin.trustSafety.blocks.description')"
          :state="justification.trim() ? blockState : 'empty'"
          :empty-text="
            justification.trim()
              ? $t('dashboard.admin.trustSafety.blocks.empty')
              : $t('dashboard.admin.trustSafety.idle')
          "
          :error-text="$t('dashboard.admin.trustSafety.error')"
          @retry="blocks.refetch()"
        >
          <RowGroup>
            <TrustBlockRow
              v-for="block in blockRows"
              :key="block.id"
              :block="block"
              :can-lift="canManageBlocks"
              @lift="step = { kind: 'lift', block }"
            />
          </RowGroup>
          <template #footer>
            <div class="grid w-full gap-2">
              <p class="text-sm font-medium">{{ $t("dashboard.admin.trustSafety.apply.title") }}</p>
              <div class="grid gap-2">
                <Field>
                  <FieldLabel for="ts-block-target">{{
                    $t("dashboard.admin.trustSafety.apply.target")
                  }}</FieldLabel>
                  <SupportPersonPicker
                    data-block-target
                    input-id="ts-block-target"
                    :person="targetPerson"
                    :reason="justification"
                    :wait-hint="$t('dashboard.admin.trustSafety.apply.targetWait')"
                    @pick="targetPerson = $event"
                  />
                  <FieldError v-if="targetPerson && !targetId">
                    {{ $t("dashboard.admin.trustSafety.apply.noTwitchId") }}
                  </FieldError>
                </Field>
                <Field>
                  <FieldLabel for="ts-block-reason">{{
                    $t("dashboard.admin.trustSafety.apply.reasonLabel")
                  }}</FieldLabel>
                  <Input
                    id="ts-block-reason"
                    v-model="reason"
                    data-block-reason
                    :placeholder="$t('dashboard.admin.trustSafety.apply.reason')"
                  />
                </Field>
              </div>
              <div class="flex flex-wrap gap-2">
                <Button
                  variant="outline"
                  :disabled="!justification.trim() || !targetId.trim()"
                  @click="startPreview"
                >
                  {{ $t("dashboard.admin.trustSafety.apply.preview") }}
                </Button>
                <Button v-if="shownPreview" variant="destructive" @click="step = { kind: 'apply' }">
                  {{ $t("dashboard.admin.trustSafety.apply.action") }}
                </Button>
              </div>
              <InlineNotice v-if="previewFailed" tone="error" compact data-preview-error>
                {{ $t("dashboard.admin.trustSafety.apply.previewFailed") }}
              </InlineNotice>
              <p v-if="shownPreview" class="text-xs text-muted-foreground">
                {{
                  $t("dashboard.admin.trustSafety.apply.previewResult", {
                    name: shownPreview.targetDisplayName ?? targetId,
                    count: previewCount,
                  })
                }}
                {{ tenantNames }}
              </p>
            </div>
          </template>
        </PanelCard>
      </div>
    </div>

    <FormDialog
      :open="step !== null"
      :title="dialogTitle"
      :description="consequence"
      :action="dialogAction"
      :pending="pending"
      :destructive="step?.kind === 'apply'"
      :error="failed ? $t('dashboard.admin.trustSafety.failed') : undefined"
      @update:open="close"
      @submit="submit"
    />
  </PageBody>
</template>
