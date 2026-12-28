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
// The ad scheduler policy: how the bot snoozes or starts ads from chat activity while the channel is live.
// The status card shows the live signal, the next ad and the last decision with its reason.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';
import Check from '~icons/nnz/check';

import {
  useAdScheduler,
  useSaveAdScheduler,
  type AdSchedulerMode,
  type AdSchedulerSettings,
} from '@/api/adScheduler';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import { RadioGroup, RadioGroupItem } from '@/components/ui/radio-group';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useOffReason } from '@/composables/useOffReason';
import { usePanelState } from '@/composables/usePanelState';
import { useSettingsDraft } from '@/composables/useSettingsDraft';
import { useTouched } from '@/composables/useTouched';
import { clockTime } from '@/lib/time';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';
import { errorKey, outcomeKey, reasonSentence } from './adWords';

const MANAGE = 'ads:policy:manage';
const MODES = ['Off', 'WarnOnly', 'DelayOnly', 'Full'] as const satisfies readonly AdSchedulerMode[];

const { t, n, locale } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const { saveOff } = useOffReason();

const { check } = useTouched();

const status = useAdScheduler(channelId);
const save = useSaveAdScheduler(channelId);
const panelState = usePanelState(status);
const canManage = computed<boolean>(() => can(MANAGE));

// Full mode starts ads, so it needs the streamer's own tick first.
function needsOptIn(policy: AdSchedulerSettings): boolean {
  return policy.mode === 'Full' && !policy.fullModeOptIn;
}

const {
  draft,
  dirty,
  submit,
  unsaved,
} = useSettingsDraft<AdSchedulerSettings | null>({
  saved: () => status.data.value?.settings ?? null,
  writable: () => canManage.value,
  canSend: (policy) => !needsOptIn(policy),
  send,
  refused,
});

const fullNeedsOptIn = computed<boolean>(() => draft.value !== null && needsOptIn(draft.value));

const numberFields = [
  'busyMessagesPerMinute',
  'quietMessagesPerMinute',
  'holdOffMinutes',
  'maxSnoozesPerStream',
  'targetAdsPerHour',
] as const;

const holdOffFields = ['holdOffOnRaid', 'holdOffOnHypeTrain', 'holdOffOnSubBurst', 'holdOffOnGoal'] as const;

// The last decision in words: what happened, then why.
const lastDecisionText = computed<string>(() => {
  const code = status.data.value?.lastDecision;

  if (!code)
    return t('dashboard.settings.adScheduler.status.none');

  const outcome = t(outcomeKey(code));
  const why = reasonSentence(status.data.value?.lastDecisionReason);

  return why
    ? `${outcome} ${t(why.key, { count: why.count })}`
    : outcome;
});

// The contract types a double as number or string, so the rate is read as a number first.
function rate(value: number | string): string {
  return n(Number(value), { minimumFractionDigits: 1, maximumFractionDigits: 1 });
}

function nextAdText(iso: string | null | undefined): string {
  if (!iso || new Date(iso) <= new Date())
    return t('dashboard.settings.adScheduler.status.noAd');

  return clockTime(iso, new Date(), locale.value);
}

async function send(policy: AdSchedulerSettings): Promise<void> {
  await save.mutateAsync(policy);
  toast.success(t('dashboard.settings.adScheduler.saved'));
}

function refused(error: Error): void {
  toast.error(t('dashboard.settings.adScheduler.saveError', { reason: error.message }));
}

function submitChecked(): void {
  if (!check())
    return;

  submit();
}

// Saving the policy clears the block, so Try again sends the saved policy once more.
function retry(): void {
  const saved = status.data.value?.settings;

  if (saved !== undefined && !save.isPending.value) {
    save.mutate(saved, {
      onSuccess: () => toast.success(t('dashboard.settings.adScheduler.saved')),
      onError: refused,
    });
  }
}

const blockedRetry = computed<(() => void) | undefined>(() =>
  canManage.value && status.data.value?.errorBlocked
    ? retry
    : undefined);
</script>

<template>
  <SettingsPageFrame :crumb="$t('dashboard.settings.adScheduler.crumb')" :unsaved="unsaved">
    <template v-if="canManage" #actions>
      <Button
        data-save
        :variant="dirty ? 'default' : 'outline'"
        :loading="save.isPending.value"
        :disabled-reason="saveOff({ dirty, invalid: fullNeedsOptIn })"
        @click="submitChecked"
      >
        <Check aria-hidden="true" />
        {{
          save.isPending.value
            ? $t("dashboard.settings.adScheduler.saving")
            : $t("dashboard.settings.adScheduler.save")
        }}
      </Button>
    </template>

    <p class="text-sm text-muted-foreground">{{ $t("dashboard.settings.adScheduler.explain") }}</p>

    <template v-if="panelState === 'ready' && status.data.value && draft">
      <section class="rounded-xl border bg-card p-6" data-section="status">
        <h2 class="text-base font-medium">{{ $t("dashboard.settings.adScheduler.status.title") }}</h2>
        <dl class="mt-4 grid gap-3 text-sm sm:grid-cols-2">
          <div>
            <dt class="text-muted-foreground">{{ $t("dashboard.settings.adScheduler.status.rate") }}</dt>
            <dd data-signal-rate>
              {{ rate(status.data.value.signal.messagesPerMinute) }}
              {{ $t("dashboard.settings.adScheduler.status.average", { count: rate(status.data.value.signal.baselineMessagesPerMinute) }) }}
            </dd>
          </div>
          <div>
            <dt class="text-muted-foreground">{{ $t("dashboard.settings.adScheduler.status.chatters") }}</dt>
            <dd>{{ status.data.value.signal.uniqueChatters }}</dd>
          </div>
          <div>
            <dt class="text-muted-foreground">{{ $t("dashboard.settings.adScheduler.status.nextAd") }}</dt>
            <dd data-next-ad>
              {{ nextAdText(status.data.value.nextAdAt) }}
            </dd>
          </div>
          <div>
            <dt class="text-muted-foreground">{{ $t("dashboard.settings.adScheduler.status.lastDecision") }}</dt>
            <dd data-last-decision>
              {{ lastDecisionText }}
            </dd>
          </div>
        </dl>
        <InlineNotice
          v-if="status.data.value.lastError"
          data-last-error
          tone="error"
          compact
          class="mt-4"
          :on-retry="blockedRetry"
        >
          {{ $t(errorKey(status.data.value.lastError)) }}
          <template v-if="status.data.value.errorBlocked">
            {{ $t("dashboard.settings.adScheduler.status.blocked") }}
          </template>
        </InlineNotice>
        <ul class="mt-4 space-y-1 text-sm text-muted-foreground" data-platforms>
          <li v-for="platform in status.data.value.platforms" :key="platform.platform">
            {{
              platform.supported
                ? $t("dashboard.settings.adScheduler.platformSupported", { platform: platform.platform })
                : $t("dashboard.settings.adScheduler.platformUnsupported", { platform: platform.platform })
            }}
          </li>
        </ul>
      </section>

      <section class="rounded-xl border bg-card p-6" data-section="mode">
        <h2 class="text-base font-medium">{{ $t("dashboard.settings.adScheduler.mode.title") }}</h2>
        <RadioGroup
          v-model="draft.mode"
          class="mt-4 gap-3"
          :disabled="!canManage"
        >
          <div v-for="mode in MODES" :key="mode" class="flex items-start gap-3">
            <RadioGroupItem :id="`ad-mode-${mode}`" :value="mode" />
            <div>
              <FieldLabel :for="`ad-mode-${mode}`">{{ $t(`dashboard.settings.adScheduler.mode.${mode}`) }}</FieldLabel>
              <p class="text-sm text-muted-foreground">{{ $t(`dashboard.settings.adScheduler.mode.${mode}Hint`) }}</p>
            </div>
          </div>
        </RadioGroup>
        <LabeledSwitch
          v-if="draft.mode === 'Full'"
          v-model="draft.fullModeOptIn"
          action="ads:policy:manage"
          class="mt-4"
          :label="$t('dashboard.settings.adScheduler.mode.optIn')"
        />
        <InlineNotice v-if="fullNeedsOptIn" tone="error" compact class="mt-2">
          {{ $t("dashboard.settings.adScheduler.mode.optInRequired") }}
        </InlineNotice>
      </section>

      <section class="rounded-xl border bg-card p-6" data-section="thresholds">
        <h2 class="text-base font-medium">{{ $t("dashboard.settings.adScheduler.thresholds.title") }}</h2>
        <div class="mt-4 grid gap-4 sm:grid-cols-2">
          <Field v-for="field in numberFields" :key="field">
            <FieldLabel :for="`ad-${field}`">{{ $t(`dashboard.settings.adScheduler.thresholds.${field}`) }}</FieldLabel>
            <NumberInput
              :id="`ad-${field}`"
              v-model="draft[field]"
              :min="0"
              :disabled="!canManage"
            />
          </Field>
        </div>
      </section>

      <section class="rounded-xl border bg-card p-6" data-section="holdoff">
        <h2 class="text-base font-medium">{{ $t("dashboard.settings.adScheduler.holdOff.title") }}</h2>
        <div class="mt-4 space-y-3">
          <LabeledSwitch
            v-for="field in holdOffFields"
            :key="field"
            v-model="draft[field]"
            action="ads:policy:manage"
            :data-field="field"
            :label="$t(`dashboard.settings.adScheduler.holdOff.${field}`)"
          />
        </div>
      </section>
    </template>
    <PanelCard
      v-else
      tier="lead"
      class="min-h-40"
      :title="$t('frame.nav.settingsPages.adScheduler')"
      :state="panelState"
      :error-text="$t('dashboard.settings.adScheduler.loadError')"
      :error="status.error.value"
      @retry="status.refetch()"
    />
  </SettingsPageFrame>
</template>
