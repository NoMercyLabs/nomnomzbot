<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The steps of a key that is being made, folded in the form: the head says how many are picked, and a refusal
// shows under it, also while it is shut.
import { ref } from 'vue';

import FoldedSection from '@/components/layout/FoldedSection.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';

import KeyStepPicker from './KeyStepPicker.vue';

defineProps<{ error?: string }>();

const picks = defineModel<string[]>({ required: true });
const open = ref(false);
</script>

<template>
  <div data-new-key-steps class="grid min-w-0 gap-2">
    <FoldedSection
      v-model:open="open"
      name="key-steps"
      :title="$t('dashboard.settings.apiDevices.steps.title')"
      :summary="$t('dashboard.settings.apiDevices.steps.picked', { count: picks.length })"
    >
      <KeyStepPicker v-model="picks" />
    </FoldedSection>
    <InlineNotice v-if="error" data-steps-error tone="error" compact>{{ error }}</InlineNotice>
  </div>
</template>
