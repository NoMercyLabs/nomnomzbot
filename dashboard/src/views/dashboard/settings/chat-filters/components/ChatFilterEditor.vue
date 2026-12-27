<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open chat filter beside the list, with a sample message to try against it before the change is saved.
import { computed } from 'vue';

import { useSaveChatFilter, useToggleChatFilter, type ChatFilter } from '@/api/chatFilters';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import ResourceEditor from '@/components/layout/ResourceEditor.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useEditorForm } from '@/composables/useEditorForm';

import { problems, toDraft, toRequest, type ChatFilterDraft } from '../chatFilterDraft';
import ChatFilterFields from './ChatFilterFields.vue';
import ChatFilterTry from './ChatFilterTry.vue';

const props = defineProps<{ filter: ChatFilter }>();

defineEmits<{ remove: [] }>();

const { can } = useCan();
const { channelId } = useCurrentChannel();
const save = useSaveChatFilter(channelId);
const toggle = useToggleChatFilter(channelId);

const writable = computed(() => can('moderation:filter:write'));

const { form, failure, dirtyCount, attempt, submit, discard } = useEditorForm<ChatFilterDraft>({
  saved: () => toDraft(props.filter),
  send: (draft) => {
    const request = toRequest(draft, props.filter.isEnabled, props.filter);

    return save.mutateAsync({ existing: props.filter, request });
  },
});

async function saveValid(): Promise<void> {
  // The field itself says what is wrong.
  if (problems(form.value).length > 0) return;

  await submit();
}

async function flip(): Promise<void> {
  const change = { filter: props.filter, isEnabled: !props.filter.isEnabled };

  await attempt(() => toggle.mutateAsync(change));
}
</script>

<template>
  <ResourceEditor
    data-filter-editor
    :title="filter.name"
    :writable="writable"
    :deletable="writable"
    :dirty-count="dirtyCount"
    :saving="save.isPending.value"
    :failure="failure"
    :confirm-title="$t('dashboard.settings.chatFilters.removeTitle', { name: filter.name })"
    :confirm-description="$t('dashboard.settings.chatFilters.removeDescription')"
    :confirm-action="$t('dashboard.settings.chatFilters.removeAction')"
    @save="saveValid"
    @discard="discard"
    @remove="$emit('remove')"
  >
    <template #actions>
      <LabeledSwitch
        action="moderation:filter:write"
        :label="$t('resourceEditor.enabled')"
        :help="$t('resourceEditor.enabledHelp')"
        :model-value="filter.isEnabled"
        :disabled="toggle.isPending.value"
        @update:model-value="flip"
      />
    </template>
    <ChatFilterFields v-model:draft="form" marked saved />
    <template v-if="writable" #after>
      <ChatFilterTry :draft="form" />
    </template>
  </ResourceEditor>
</template>
