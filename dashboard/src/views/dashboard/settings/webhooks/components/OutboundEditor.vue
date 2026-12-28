<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open outbound webhook beside the list: when it last delivered, its settings, a test and its delivery log.
// A webhook the bot switched off after repeated failures says why and offers to turn back on.
import Send from '~icons/nnz/paper-plane-send';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  fetchOutboundWebhookBlastRadius,
  useReenableOutboundWebhook,
  useRotateOutboundWebhookSecret,
  useSaveOutboundWebhook,
  useTestOutboundWebhook,
  type OutboundWebhook,
  type WebhookTestResult,
} from '@/api/webhooks';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import ResourceEditor from '@/components/layout/ResourceEditor.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useEditorForm } from '@/composables/useEditorForm';
import { useFormattedTime } from '@/composables/useTime';
import { DASH } from '@/lib/text';

import { badHeaderLine, outboundDraft, outboundForm, type OutboundForm } from '../outboundForm';
import { useWebhookConsequences } from '../useWebhookConsequences';
import OutboundDeliveriesCard from './OutboundDeliveriesCard.vue';
import OutboundFields from './OutboundFields.vue';
import RotateButton from './RotateButton.vue';

const props = defineProps<{ endpoint: OutboundWebhook }>();

const emit = defineEmits<{ remove: []; secret: [secret: string | null] }>();

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const save = useSaveOutboundWebhook(channelId);
const reenable = useReenableOutboundWebhook(channelId);
const rotate = useRotateOutboundWebhookSecret(channelId);
const test = useTestOutboundWebhook(channelId);
const consequencesOf = useWebhookConsequences();

const writable = computed(() => can('webhooks:outbound:write'));
const switchedOff = computed(() => Boolean(props.endpoint.disabledAt));
const lastDelivery = useFormattedTime(() => props.endpoint.lastDeliveryAt, 'dateTime');
const outcome = ref<WebhookTestResult | undefined>(undefined);

async function send(draft: OutboundForm, isEnabled: boolean): Promise<void> {
  const change = outboundDraft(draft, props.endpoint, isEnabled);

  await save.mutateAsync({ id: props.endpoint.id, draft: change });
}

function problemOf(draft: OutboundForm): string | undefined {
  const line = badHeaderLine(draft);

  return line === undefined
    ? undefined
    : t('dashboard.settings.webhooks.outbound.headersInvalid', { line });
}

const { form, failure, dirtyCount, attempt, submit, discard } = useEditorForm<OutboundForm>({
  saved: () => outboundForm(props.endpoint),
  problem: problemOf,
  send: (draft) => send(draft, props.endpoint.isEnabled),
  writeOnly: ['headerText'],
});

async function sendTest(): Promise<void> {
  outcome.value = undefined;

  await attempt(async () => {
    outcome.value = await test.mutateAsync(props.endpoint.id);
  });
}

async function newSecret(): Promise<void> {
  await attempt(async () => {
    emit('secret', await rotate.mutateAsync(props.endpoint.id));
  });
}

async function countConsequences(): Promise<string[]> {
  const blast = await fetchOutboundWebhookBlastRadius(channelId.value as string, props.endpoint.id);

  return [t('dashboard.settings.webhooks.delete.outboundStops'), ...consequencesOf(blast)];
}
</script>

<template>
  <ResourceEditor
    data-outbound-editor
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
    @remove="emit('remove')"
  >
    <template #actions>
      <LabeledSwitch
        action="webhooks:outbound:write"
        :label="$t('resourceEditor.enabled')"
        :help="$t('resourceEditor.enabledHelp')"
        :model-value="endpoint.isEnabled"
        :disabled="save.isPending.value"
        @update:model-value="attempt(() => send(outboundForm(endpoint), !endpoint.isEnabled))"
      />
    </template>
    <template #before>
      <div class="grid gap-3">
        <InlineNotice v-if="switchedOff"
                      tone="error"
                      compact
                      role="status"
                      data-switched-off
        >
          {{ endpoint.disabledReason || $t('dashboard.settings.webhooks.outbound.switchedOff') }}
        </InlineNotice>
        <div class="flex flex-wrap items-center justify-between gap-2">
          <p data-last-delivery class="text-sm text-muted-foreground">
            {{
              lastDelivery
                ? $t('dashboard.settings.webhooks.outbound.lastDelivery', { when: lastDelivery })
                : $t('dashboard.settings.webhooks.outbound.neverDelivered')
            }}
          </p>
          <div v-if="can('webhooks:outbound:write')" class="flex flex-wrap gap-2">
            <Button
              v-if="switchedOff"
              type="button"
              variant="outline"
              data-outbound-reenable
              :loading="reenable.isPending.value"
              @click="attempt(() => reenable.mutateAsync(endpoint.id))"
            >
              {{ $t('dashboard.settings.webhooks.outbound.reenable') }}
            </Button>
            <RotateButton
              :label="$t('dashboard.settings.webhooks.outbound.rotate')"
              :title="$t('dashboard.settings.webhooks.outbound.rotateTitle', { name: endpoint.name })"
              :description="$t('dashboard.settings.webhooks.outbound.rotateDescription')"
              :pending="rotate.isPending.value"
              @confirm="newSecret"
            />
          </div>
        </div>
        <InlineNotice
          v-if="outcome"
          data-test-result
          role="status"
          compact
          :tone="outcome.delivered ? 'info' : 'error'"
        >
          {{
            $t(
              outcome.delivered
                ? 'dashboard.settings.webhooks.outbound.testDelivered'
                : 'dashboard.settings.webhooks.outbound.testFailed',
              {
                code: outcome.responseCode ?? DASH,
                ms: outcome.durationMs ?? DASH,
                error: outcome.error ?? '',
              },
            )
          }}
        </InlineNotice>
      </div>
    </template>
    <OutboundFields v-model:form="form" saved />
    <template v-if="can('webhooks:outbound:read')" #after>
      <OutboundDeliveriesCard :endpoint="endpoint" />
    </template>
    <template v-if="can('webhooks:outbound:write')" #extra>
      <Button
        type="button"
        variant="ghost"
        size="sm"
        data-outbound-test
        :loading="test.isPending.value"
        @click="sendTest"
      >
        <Send aria-hidden="true" />
        {{ $t('dashboard.settings.webhooks.outbound.test') }}
      </Button>
    </template>
  </ResourceEditor>
</template>
