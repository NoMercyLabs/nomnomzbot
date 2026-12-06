<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open inbound webhook beside the list: how many calls came in, the link the provider posts to, and its
// settings. A saved secret is never shown; an empty secret keeps it.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  fetchInboundWebhookBlastRadius,
  useRotateInboundWebhookLink,
  useSaveInboundWebhook,
  useSetInboundWebhookEnabled,
  type InboundWebhook,
} from '@/api/webhooks';
import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import ResourceEditor from '@/components/layout/ResourceEditor.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useEditorForm } from '@/composables/useEditorForm';
import { useFormattedTime } from '@/composables/useTime';

import { inboundDraft, inboundForm, missingFields, type InboundForm } from '../inboundForm';
import { useWebhookConsequences } from '../useWebhookConsequences';
import InboundFields from './InboundFields.vue';
import RotateButton from './RotateButton.vue';

const props = defineProps<{ endpoint: InboundWebhook }>();

defineEmits<{ remove: [] }>();

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const save = useSaveInboundWebhook(channelId);
const setEnabled = useSetInboundWebhookEnabled(channelId);
const rotate = useRotateInboundWebhookLink(channelId);
const consequencesOf = useWebhookConsequences();

const writable = computed(() => can('webhooks:inbound:write'));
const lastReceived = useFormattedTime(() => props.endpoint.lastReceivedAt, 'dateTime');

function problemOf(draft: InboundForm): string | undefined {
  const fields = missingFields(draft, true)
    .map((field) => t(`dashboard.settings.webhooks.inbound.${field}`))
    .join(', ');

  return fields === ''
    ? undefined
    : t('dashboard.settings.webhooks.inbound.missing', { fields });
}

const { form, failure, dirtyCount, attempt, submit, discard } = useEditorForm<InboundForm>({
  saved: () => inboundForm(props.endpoint),
  problem: problemOf,
  send: (draft) =>
    save.mutateAsync({ id: props.endpoint.id, draft: inboundDraft(draft, props.endpoint) }),
  writeOnly: ['secret'],
});

async function flip(): Promise<void> {
  const { id, isEnabled } = props.endpoint;

  await attempt(() => setEnabled.mutateAsync({ id, isEnabled: !isEnabled }));
}

async function newLink(): Promise<void> {
  await attempt(async () => {
    await rotate.mutateAsync(props.endpoint.id);
  });
}

async function countConsequences(): Promise<string[]> {
  return consequencesOf(
    await fetchInboundWebhookBlastRadius(channelId.value as string, props.endpoint.id),
  );
}
</script>

<template>
  <ResourceEditor
    data-inbound-editor
    :title="endpoint.name"
    :writable="writable"
    :deletable="writable"
    :dirty-count="dirtyCount"
    :saving="save.isPending.value"
    :failure="failure"
    :confirm-title="$t('dashboard.settings.webhooks.delete.title', { name: endpoint.name })"
    :confirm-description="$t('dashboard.settings.webhooks.delete.description')"
    :confirm-action="$t('dashboard.settings.webhooks.delete.action')"
    :count-consequences="countConsequences"
    @save="submit"
    @discard="discard"
    @remove="$emit('remove')"
  >
    <template #actions>
      <LabeledSwitch
        action="webhooks:inbound:write"
        :label="$t('resourceEditor.enabled')"
        :help="$t('resourceEditor.enabledHelp')"
        :model-value="endpoint.isEnabled"
        :disabled="setEnabled.isPending.value"
        @update:model-value="flip"
      />
    </template>
    <template #before>
      <div class="flex flex-wrap items-center justify-between gap-2">
        <p data-last-received class="text-sm text-muted-foreground">
          {{
            lastReceived
              ? $t('dashboard.settings.webhooks.inbound.lastReceived', {
                count: Number(endpoint.receiveCount),
                when: lastReceived,
              })
              : $t('dashboard.settings.webhooks.inbound.neverReceived')
          }}
        </p>
        <div class="flex flex-wrap gap-2">
          <CopyLinkButton
            :url="endpoint.ingestUrl"
            :label="$t('dashboard.settings.webhooks.inbound.copyLink')"
          />
          <RotateButton
            v-if="can('webhooks:inbound:write')"
            :label="$t('dashboard.settings.webhooks.inbound.rotate')"
            :title="$t('dashboard.settings.webhooks.inbound.rotateTitle', { name: endpoint.name })"
            :description="$t('dashboard.settings.webhooks.inbound.rotateDescription')"
            :pending="rotate.isPending.value"
            @confirm="newLink"
          />
        </div>
      </div>
    </template>
    <InboundFields v-model:form="form" saved />
  </ResourceEditor>
</template>
