<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open leaderboard beside the list. Its switch shows it to viewers or hides it, at once; the fields are a
// draft that Save sends.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSaveLeaderboardConfig, type LeaderboardConfig } from '@/api/economy';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useEditorForm } from '@/composables/useEditorForm';

import {
  leaderboardChange,
  leaderboardForm,
  visibilityChange,
  type LeaderboardForm,
} from '../economyForms';
import ResourceEditor from '@/components/layout/ResourceEditor.vue';
import LeaderboardFields from './LeaderboardFields.vue';

const props = defineProps<{ config: LeaderboardConfig; title: string }>();

defineEmits<{ remove: [] }>();

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const save = useSaveLeaderboardConfig(channelId);
const writable = computed<boolean>(() => can('economy:leaderboards:config:write'));

const { form, failure, dirtyCount, attempt, submit, discard } = useEditorForm<LeaderboardForm>({
  saved: () => leaderboardForm(props.config),
  problem: (draft) =>
    draft.scope === 'jar' && draft.jarId === ''
      ? t('dashboard.economy.leaderboards.dialog.jarRequired')
      : undefined,
  send: (draft) => save.mutateAsync(leaderboardChange(draft, props.config)),
});

function toggle(): Promise<void> {
  const change = visibilityChange(props.config);

  return attempt(() => save.mutateAsync(change));
}
</script>

<template>
  <ResourceEditor
    data-leaderboard-editor
    :title="title"
    :writable="writable"
    :deletable="can('economy:leaderboards:config:delete')"
    :dirty-count="dirtyCount"
    :saving="save.isPending.value"
    :failure="failure"
    :confirm-title="$t('dashboard.economy.leaderboards.confirmTitle')"
    :confirm-description="$t('dashboard.economy.leaderboards.confirmBody')"
    :confirm-action="$t('dashboard.economy.leaderboards.confirmAction')"
    @save="submit"
    @discard="discard"
    @remove="$emit('remove')"
  >
    <template #actions>
      <LabeledSwitch
        action="economy:leaderboards:config:write"
        :label="$t('dashboard.economy.leaderboards.public')"
        :help="$t('dashboard.economy.leaderboards.publicHelp')"
        :model-value="config.isPublic"
        @update:model-value="toggle"
      />
    </template>
    <LeaderboardFields v-model:form="form" />
  </ResourceEditor>
</template>
