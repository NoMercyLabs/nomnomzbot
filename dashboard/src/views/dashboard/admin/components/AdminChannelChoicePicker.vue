<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import type { AdminChannelPage } from '@/api/admin';
import PersonPicker from '@/components/layout/PersonPicker.vue';
import type { PersonChoice } from '@/lib/person';

import { useChannelChoiceSearch } from './tenantSearch';

const props = defineProps<{
  page: AdminChannelPage;
  picked: PersonChoice | null;
  label?: string;
  inputId?: string;
}>();

const emit = defineEmits<{ pick: [channel: PersonChoice | null] }>();

const {
  search,
  state,
  people,
  error,
  retry,
} = useChannelChoiceSearch(() => props.page);
</script>

<template>
  <PersonPicker
    v-model:search="search"
    subject="channel"
    :picked="picked"
    :people="people"
    :state="state"
    :error="error"
    :label="label"
    :input-id="inputId"
    @pick="emit('pick', $event)"
    @retry="retry"
  />
</template>
