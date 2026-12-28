<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel's escalation ladder: how repeat offenses step up from a warning to a timeout to a ban.
// The page edits a draft and sends the whole policy in one save; a refusal from the bot lands on the row it names.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useEscalationPolicy, useSaveEscalationPolicy } from '@/api/escalationPolicy';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import ReadOnlyScope from '@/components/layout/ReadOnlyScope.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useSettingsDraft } from '@/composables/useSettingsDraft';
import { useTouched } from '@/composables/useTouched';
import { errorText, refusalProblems } from '@/lib/errors';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';

import ContentPurgePanel from './components/ContentPurgePanel.vue';
import LadderPanel from './components/LadderPanel.vue';
import PolicyPanel from './components/PolicyPanel.vue';
import { sameDraft, toChange, toDraft, type EscalationDraft } from './escalationDraft';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();

const canManage = computed(() => can('moderation:escalation:write'));
const { check } = useTouched();

const policy = useEscalationPolicy(channelId);
const save = useSaveEscalationPolicy(channelId);

const rowErrors = ref<Partial<Record<string, string>>>({});
const saveError = ref('');

const shipped = computed(() => policy.data.value?.defaults ?? null);
const limits = computed(() => policy.data.value?.limits ?? null);

const {
  draft,
  dirty,
  submit,
  unsaved,
} = useSettingsDraft<EscalationDraft | null>({
  saved: () =>
    policy.data.value
      ? toDraft(policy.data.value)
      : null,
  writable: () => canManage.value,
  send,
  refused: refuse,
});

watch(
  draft,
  () => {
    rowErrors.value = {};
    saveError.value = '';
  },
  { deep: true },
);

const atDefaults = computed(
  () =>
    draft.value === null ||
    shipped.value === null ||
    sameDraft(draft.value, toDraft(shipped.value)),
);
const state = computed(() => {
  if (policy.isError.value)
    return 'error';

  return draft.value === null
    ? 'loading'
    : 'ready';
});

function resetAll(): void {
  if (shipped.value !== null) {
    draft.value = toDraft(shipped.value);
  }
}

function submitChecked(): void {
  if (!check())
    return;

  submit();
}

function refuse(error: Error): void {
  const problems = refusalProblems(error);

  if (problems.length === 0) {
    saveError.value = `${t('dashboard.settings.escalation.saveError')} ${errorText(error, t)}`;

    return;
  }

  const lines = problems.map((problem) => [problem.field, t(problem.reason)] as const);

  rowErrors.value = Object.fromEntries(lines);
}

async function send(form: EscalationDraft): Promise<void> {
  await save.mutateAsync(toChange(form));
}
</script>

<template>
  <SettingsPageFrame :crumb="$t('dashboard.settings.escalation.crumb')" :unsaved="unsaved">
    <template v-if="canManage" #actions>
      <Button
        variant="ghost"
        size="sm"
        data-action="reset-all"
        :disabled-reason="atDefaults ? $t('common.off.atDefaults') : undefined"
        @click="resetAll"
      >
        {{ $t("common.resetToDefaults") }}
      </Button>
      <Button
        size="sm"
        data-action="save"
        :variant="dirty ? 'default' : 'outline'"
        :loading="save.isPending.value"
        :disabled-reason="dirty ? undefined : $t('common.off.noChanges')"
        @click="submitChecked"
      >
        {{ $t("dashboard.settings.escalation.save") }}
      </Button>
    </template>
    <div data-view="escalation" class="grid gap-4">
      <PanelCard
        v-if="state !== 'ready'"
        :title="$t('frame.nav.settingsPages.escalation')"
        tier="quiet"
        pad
        :state="state"
        :error-text="$t('dashboard.settings.escalation.loadError')"
        :error="policy.error.value"
        @retry="policy.refetch()"
      />
      <ReadOnlyScope v-else-if="draft && shipped && limits" :read-only="!canManage">
        <InlineNotice v-if="saveError"
                      data-save-error
                      tone="error"
                      compact
                      class="mb-4"
        >
          {{ saveError }}
        </InlineNotice>
        <div class="grid gap-4">
          <PolicyPanel v-model="draft" :shipped="shipped" :limits="limits" :errors="rowErrors" />
          <LadderPanel v-model="draft" :limits="limits" :errors="rowErrors" />
          <ContentPurgePanel />
        </div>
      </ReadOnlyScope>
    </div>
  </SettingsPageFrame>
</template>
