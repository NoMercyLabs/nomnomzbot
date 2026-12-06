<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A new feed. It starts off, unless the switch in the head is turned on first.
import { ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSaveEventFeed } from '@/api/customEventFeeds';
import FormDialog from '@/components/layout/FormDialog.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText, fieldErrorLines } from '@/lib/errors';

import { feedDraft, feedForm, isNamed, type EventFeedForm } from '../eventFeedForm';
import EventFeedFields from './EventFeedFields.vue';

const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const save = useSaveEventFeed(channelId);

const form = ref<EventFeedForm>(feedForm(null));
const enabled = ref(false);
const error = ref<string | undefined>(undefined);

watch(open, (shown) => {
  if (!shown) return;

  form.value = feedForm(null);
  enabled.value = false;
  error.value = undefined;
});

async function submit(): Promise<void> {
  if (!isNamed(form.value)) {
    error.value = t('dashboard.settings.customEventFeeds.nameRequired');

    return;
  }

  error.value = undefined;

  try {
    await save.mutateAsync({ id: null, draft: feedDraft(form.value, enabled.value) });
    open.value = false;
  } catch (failure) {
    error.value = [errorText(failure, t), ...fieldErrorLines(failure)].join(' ');
  }
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    data-dialog="event-feed"
    :title="$t('dashboard.settings.customEventFeeds.create.title')"
    :description="$t('dashboard.settings.customEventFeeds.create.description')"
    :action="$t('dashboard.settings.customEventFeeds.create.action')"
    :pending="save.isPending.value"
    :error="error"
    @submit="submit"
  >
    <template #header-action>
      <LabeledSwitch
        v-model="enabled"
        data-field="enabled"
        :label="$t('dashboard.settings.customEventFeeds.enabled')"
        :help="$t('dashboard.settings.customEventFeeds.enabledHelp')"
      />
    </template>
    <EventFeedFields v-model:form="form" :has-secret="false" />
  </FormDialog>
</template>
