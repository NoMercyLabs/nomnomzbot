<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one picker for the event a test runs with: every event by its plain name, A to Z, with a search box.
// "No event" comes first.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import OptionSelect, { type Choice } from '@/components/layout/OptionSelect.vue';
import type { TestTrigger } from '@/composables/useEditorBridge';
import { byText } from '@/lib/order';

import { useTestEventName } from './useTestEventName';

const props = defineProps<{ triggers: readonly TestTrigger[] }>();

const picked = defineModel<string | null>({ required: true });

const { t } = useI18n();
const nameOf = useTestEventName();

const choices = computed<Choice[]>(() => {
  const events = props.triggers
    .map((trigger) => ({ value: trigger.id, label: nameOf(trigger) }))
    .sort(byText((choice) => choice.label));

  return [{ value: '', label: t('codeEditor.testRun.noEvent') }, ...events];
});

const choice = computed<string>({
  get: () => picked.value ?? '',
  set: (id) => {
    picked.value = id || null;
  },
});
</script>

<template>
  <OptionSelect
    v-model="choice"
    searchable
    :options="choices"
    :search-placeholder="$t('codeEditor.testRun.findEvent')"
    :empty-text="$t('codeEditor.testRun.noEventFound')"
  />
</template>
