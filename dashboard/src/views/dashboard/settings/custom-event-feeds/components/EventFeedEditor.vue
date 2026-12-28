<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open feed beside the list: the event it makes, when data last came, the fields that failed on it, the link a
// source posts to, and its settings. A saved secret is never shown; an empty secret keeps it.
import Lightning from '~icons/nnz/lightning';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  fetchEventFeedBlastRadius,
  useSaveEventFeed,
  type EventFeed,
} from '@/api/customEventFeeds';
import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import ResourceEditor from '@/components/layout/ResourceEditor.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useEditorForm } from '@/composables/useEditorForm';
import { useFormattedTime } from '@/composables/useTime';
import { humanize } from '@/lib/text';

import { feedDraft, feedForm, isNamed, type EventFeedForm } from '../eventFeedForm';
import EventFeedFields from './EventFeedFields.vue';
import TestFeedDialog from './TestFeedDialog.vue';

const props = defineProps<{ feed: EventFeed }>();

defineEmits<{ remove: [] }>();

const { t, te } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const save = useSaveEventFeed(channelId);
const testing = ref(false);

const failedFields = computed<string>(() => Object.keys(props.feed.fieldErrors).join(', '));
const lastReceived = useFormattedTime(() => props.feed.lastReceivedAt, 'dateTime');

// Why the last check failed. A kind this page does not know yet still says that it failed.
const reason = computed<string>(() => {
  const error = props.feed.lastError;

  if (!error)
    return '';

  const path = `dashboard.settings.customEventFeeds.lastError.${error.kind}`;

  return te(path)
    ? t(path, { status: error.httpStatus ?? '' })
    : t('dashboard.settings.customEventFeeds.lastError.other');
});

async function send(draft: EventFeedForm, isEnabled: boolean): Promise<void> {
  await save.mutateAsync({ id: props.feed.id, draft: feedDraft(draft, isEnabled) });
}

const { form, failure, dirtyCount, attempt, submit, discard } = useEditorForm<EventFeedForm>({
  saved: () => feedForm(props.feed),
  problem: (draft) =>
    isNamed(draft)
      ? undefined
      : t('dashboard.settings.customEventFeeds.nameRequired'),
  send: (draft) => send(draft, props.feed.isEnabled),
  writeOnly: ['authSecret'],
});

function categoryLabel(key: string): string {
  const path = `dashboard.settings.customEventFeeds.delete.category.${key}`;

  return te(path)
    ? t(path)
    : humanize(key);
}

async function countConsequences(): Promise<string[]> {
  const blast = await fetchEventFeedBlastRadius(props.feed.id);
  const key = blast.isMinimum
    ? 'dashboard.settings.customEventFeeds.delete.lineAtLeast'
    : 'dashboard.settings.customEventFeeds.delete.line';
  const lines = blast.categories
    .filter((category) => Number(category.count) > 0)
    .map((category) => {
      const what = categoryLabel(category.categoryKey);

      return t(key, { count: Number(category.count), what });
    });

  return lines.length > 0
    ? lines
    : [t('dashboard.settings.customEventFeeds.delete.nothing')];
}
</script>

<template>
  <ResourceEditor
    data-feed-editor
    :title="feed.displayName"
    :writable="can('customdata:write')"
    :deletable="can('customdata:write')"
    :dirty-count="dirtyCount"
    :saving="save.isPending.value"
    :failure="failure"
    :confirm-title="$t('dashboard.settings.customEventFeeds.delete.title', { name: feed.displayName })"
    :confirm-description="$t('dashboard.settings.customEventFeeds.delete.description')"
    :confirm-action="$t('dashboard.settings.customEventFeeds.delete.action')"
    :count-consequences="countConsequences"
    @save="submit"
    @discard="discard"
    @remove="$emit('remove')"
  >
    <template #actions>
      <LabeledSwitch
        action="customdata:write"
        :label="$t('resourceEditor.enabled')"
        :help="$t('resourceEditor.enabledHelp')"
        :model-value="feed.isEnabled"
        @update:model-value="attempt(() => send(feedForm(feed), !feed.isEnabled))"
      />
    </template>
    <template #before>
      <div class="grid gap-2">
        <div class="flex flex-wrap items-center justify-between gap-2">
          <p data-last-received class="text-sm text-muted-foreground">
            {{
              lastReceived
                ? $t('dashboard.settings.customEventFeeds.lastReceived', { when: lastReceived })
                : $t('dashboard.settings.customEventFeeds.neverReceived')
            }}
          </p>
          <CopyLinkButton
            v-if="feed.inboundUrl"
            :url="feed.inboundUrl"
            :label="$t('dashboard.settings.customEventFeeds.copyLink')"
          />
        </div>
        <InlineNotice v-if="reason || feed.stoppedAt"
                      tone="error"
                      compact
                      role="status"
                      data-feed-error
        >
          <template v-if="feed.stoppedAt">
            {{ $t('dashboard.settings.customEventFeeds.stoppedWhy') }}
          </template>
          {{ reason }}
        </InlineNotice>
        <InlineNotice v-if="failedFields"
                      tone="error"
                      compact
                      role="status"
                      data-field-errors
        >
          {{ $t('dashboard.settings.customEventFeeds.fieldErrors', { fields: failedFields }) }}
        </InlineNotice>
      </div>
    </template>
    <EventFeedFields v-model:form="form" :has-secret="feed.hasAuthSecret" />
    <template v-if="can('customdata:write')" #extra>
      <Button type="button"
              variant="ghost"
              size="sm"
              data-feed-test
              @click="testing = true"
      >
        <Lightning aria-hidden="true" />
        {{ $t('dashboard.settings.customEventFeeds.test.open') }}
      </Button>
    </template>
  </ResourceEditor>
  <TestFeedDialog v-if="can('customdata:write')" v-model:open="testing" :feed="feed" />
</template>
