<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Which moments the bot greets (first message ever, back after a break, watch streak), how long it waits
// between greetings, and the streak counts it celebrates. One save sends the whole config.
import Add from '~icons/nnz/add';
import Trash from '~icons/nnz/trash';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useEngagementConfig,
  useEngagementDefaults,
  useSaveEngagementConfig,
  type EngagementConfig,
} from '@/api/engagement';
import DurationInput from '@/components/layout/DurationInput.vue';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import type { PanelState } from '@/composables/usePanelState';
import RowGroup from '@/components/layout/RowGroup.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import { Button } from '@/components/ui/button';
import { Field } from '@/components/ui/field';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useOffReason } from '@/composables/useOffReason';
import { useSettingsDraft } from '@/composables/useSettingsDraft';
import { useTouched } from '@/composables/useTouched';
import { errorText, fieldErrorLines } from '@/lib/errors';

import ActionRow from '@/components/layout/ActionRow.vue';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const { saveOff } = useOffReason();
const { check } = useTouched();
const config = useEngagementConfig(channelId);
const defaults = useEngagementDefaults(channelId);
const save = useSaveEngagementConfig(channelId);

const error = ref<string | undefined>(undefined);

// Shown nowhere: the card shows the form once the saved config is in.
const nothingLoaded: EngagementConfig = {
  firstTimeChatterEnabled: false,
  returningChatterEnabled: false,
  watchStreakEnabled: false,
  greetCooldownSeconds: 0,
  streakMilestones: [],
};

const {
  draft,
  dirty,
  submit,
  discard,
} = useSettingsDraft<EngagementConfig>({
  saved: () => config.data.value ?? nothingLoaded,
  writable: () => can('engagement:write'),
  canSend,
  send,
  refused: (failure) => {
    error.value = [errorText(failure, t), ...fieldErrorLines(failure)].join(' ');
  },
});

const state = computed<PanelState>(() => {
  if (config.isError.value)
    return 'error';

  return config.isPending.value
    ? 'loading'
    : 'ready';
});

const isCountValid = (value: number): boolean => Number.isInteger(value) && value > 0;
const cooldownValid = computed(() => {
  const seconds = draft.value.greetCooldownSeconds;

  return Number.isInteger(seconds) && seconds >= 0;
});
const milestonesValid = computed(() => draft.value.streakMilestones.every(isCountValid));

function canSend(): boolean {
  return cooldownValid.value && milestonesValid.value;
}

const atDefaults = computed(() => {
  const row = defaults.data.value;
  const form = draft.value;

  if (row === undefined)
    return true;

  return (
    form.firstTimeChatterEnabled === row.firstTimeChatterEnabled &&
    form.returningChatterEnabled === row.returningChatterEnabled &&
    form.watchStreakEnabled === row.watchStreakEnabled &&
    form.greetCooldownSeconds === row.greetCooldownSeconds &&
    form.streakMilestones.join(',') === row.streakMilestones.join(',')
  );
});

// Puts the defaults in the form. Nothing is sent until the person saves.
function resetToDefaults(): void {
  const row = defaults.data.value;

  if (row !== undefined) {
    draft.value = { ...row, streakMilestones: [...row.streakMilestones] };
  }
}

// Every default sentence reads the server's value, so a changed default needs no dashboard change.
const defaultOnOff = (on: boolean | undefined): string => {
  if (on === undefined)
    return '';

  return t(
    on
      ? 'dashboard.settings.engagement.defaultOn'
      : 'dashboard.settings.engagement.defaultOff',
  );
};

const momentHelp = (key: string, on: boolean | undefined): string =>
  `${t(`dashboard.settings.engagement.${key}.description`)} ${defaultOnOff(on)}`.trim();

const cooldownHelp = computed(() => {
  const row = defaults.data.value;
  const base = t('dashboard.settings.engagement.cooldown.description');

  if (row === undefined)
    return base;

  const seconds = row.greetCooldownSeconds;

  return `${base} ${t('dashboard.settings.engagement.cooldown.default', { seconds })}`;
});

const milestonesHelp = computed(() => {
  const row = defaults.data.value;
  const base = t('dashboard.settings.engagement.milestones.description');

  if (row === undefined)
    return base;

  const counts = row.streakMilestones.join(', ');
  const fallback =
    row.streakMilestones.length === 0
      ? t('dashboard.settings.engagement.milestones.defaultNone')
      : t('dashboard.settings.engagement.milestones.defaultList', { counts });

  return `${base} ${fallback}`;
});

function submitChecked(): void {
  if (!check())
    return;

  submit();
}

function addMilestone(): void {
  const last = draft.value.streakMilestones.at(-1) ?? 0;

  draft.value.streakMilestones.push(last + 5);
}

function removeMilestone(index: number): void {
  draft.value.streakMilestones.splice(index, 1);
}

async function send(form: EngagementConfig): Promise<void> {
  error.value = undefined;
  await save.mutateAsync(form);
}
</script>

<template>
  <PanelCard
    data-view="engagement"
    class="shrink-0"
    pad
    :title="$t('dashboard.settings.engagement.title')"
    :description="$t('dashboard.settings.engagement.description')"
    :state="state"
    :error-text="$t('dashboard.settings.engagement.error')"
    :error="config.error.value"
    @retry="config.refetch()"
  >
    <form id="engagement-form" class="grid gap-6" novalidate @submit.prevent="submitChecked">
      <section class="grid gap-2" aria-labelledby="eg-moments">
        <div>
          <h3 id="eg-moments" class="text-sm font-semibold">
            {{ $t("dashboard.settings.engagement.moments.title") }}
          </h3>
        </div>
        <RowGroup>
          <SettingRow
            v-model="draft.firstTimeChatterEnabled"
            waits
            :disabled="!can('engagement:write')"
            :title="$t('dashboard.settings.engagement.firstTime.title')"
            :description="momentHelp('firstTime', defaults.data.value?.firstTimeChatterEnabled)"
          />
          <SettingRow
            v-model="draft.returningChatterEnabled"
            waits
            :disabled="!can('engagement:write')"
            :title="$t('dashboard.settings.engagement.returning.title')"
            :description="momentHelp('returning', defaults.data.value?.returningChatterEnabled)"
          />
          <SettingRow
            v-model="draft.watchStreakEnabled"
            waits
            :disabled="!can('engagement:write')"
            :title="$t('dashboard.settings.engagement.streak.title')"
            :description="momentHelp('streak', defaults.data.value?.watchStreakEnabled)"
          />
        </RowGroup>
      </section>

      <section class="grid gap-2" aria-labelledby="eg-cooldown">
        <div>
          <h3 id="eg-cooldown" class="text-sm font-semibold">
            {{ $t("dashboard.settings.engagement.cooldown.section") }}
          </h3>
        </div>
        <RowGroup>
          <ActionRow
            :title="$t('dashboard.settings.engagement.cooldown.title')"
            :description="cooldownHelp"
          >
            <Field class="w-40">
              <DurationInput
                v-model="draft.greetCooldownSeconds"
                bare="seconds"
                data-cooldown
                :disabled="!can('engagement:write')"
                :aria-label="$t('dashboard.settings.engagement.cooldown.title')"
              />
            </Field>
          </ActionRow>
        </RowGroup>
      </section>

      <section class="grid gap-2" aria-labelledby="eg-milestones">
        <div>
          <h3 id="eg-milestones" class="text-sm font-semibold">
            {{ $t("dashboard.settings.engagement.milestones.title") }}
          </h3>
          <p class="text-sm text-muted-foreground">
            {{ milestonesHelp }}
          </p>
        </div>
        <RowGroup>
          <ActionRow
            v-for="(milestone, index) in draft.streakMilestones"
            :key="index"
            :title="$t('dashboard.settings.engagement.milestones.item', { number: index + 1 })"
          >
            <Field class="w-32">
              <NumberInput
                :model-value="milestone"
                @update:model-value="draft.streakMilestones[index] = $event"
                :min="1"
                data-milestone
                :disabled="!can('engagement:write')"
                :aria-label="
                  $t('dashboard.settings.engagement.milestones.item', { number: index + 1 })
                "
              />
            </Field>
            <span class="text-sm text-muted-foreground">{{
              $t("dashboard.settings.engagement.milestones.unit")
            }}</span>
            <Button
              v-if="can('engagement:write')"
              type="button"
              variant="ghost"
              size="icon"
              data-remove-milestone
              :aria-label="
                $t('dashboard.settings.engagement.milestones.remove', { number: index + 1 })
              "
              @click="removeMilestone(index)"
            >
              <Trash class="size-5" />
            </Button>
          </ActionRow>
          <p v-if="draft.streakMilestones.length === 0" class="px-(--row-pad-x) py-2 text-sm text-muted-foreground">
            {{ $t("dashboard.settings.engagement.milestones.empty") }}
          </p>
        </RowGroup>
        <div v-if="can('engagement:write')">
          <Button
            type="button"
            variant="outline"
            size="sm"
            data-add-milestone
            @click="addMilestone"
          >
            <Add class="size-4" />
            {{ $t("dashboard.settings.engagement.milestones.add") }}
          </Button>
        </div>
      </section>

      <InlineNotice v-if="error" tone="error" compact>{{ error }}</InlineNotice>
    </form>
    <template v-if="can('engagement:write')" #footer>
      <EditorFooter
        form="engagement-form"
        :dirty="dirty"
        :save-reason="saveOff({ dirty })"
        :saving="save.isPending.value"
        @discard="discard"
      >
        <template #extra>
          <Button
            type="button"
            variant="outline"
            size="sm"
            data-reset-defaults
            :disabled-reason="atDefaults ? $t('common.off.atDefaults') : undefined"
            @click="resetToDefaults"
          >
            {{ $t("dashboard.settings.engagement.reset") }}
          </Button>
        </template>
      </EditorFooter>
    </template>
  </PanelCard>
</template>
