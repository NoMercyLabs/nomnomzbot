<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Picks one person on the platform by name. The owner shows it only once the desk is open with a reason. Each search
// is an audited read, so it waits for a pause in the typing. The operator never types an id: the pick carries it.
import { refDebounced } from '@vueuse/core';
import { computed, ref } from 'vue';

import { useSupportPeople, type SupportPeoplePage, type SupportPerson } from '@/api/adminSupport';
import PersonPicker from '@/components/layout/PersonPicker.vue';
import { usePanelState } from '@/composables/usePanelState';
import type { PersonChoice } from '@/lib/person';

const props = defineProps<{
  person: SupportPerson | null;
  inputId: string;
  reason: string;
}>();

const emit = defineEmits<{ pick: [person: SupportPerson | null] }>();

const search = ref('');
const typed = refDebounced(search, 300);
const found = useSupportPeople(typed, () => props.reason);
const answer = usePanelState(found, (page: SupportPeoplePage) =>
  (page.data ?? []).length === 0);
// Between the last key and the search the old answer is not about the typed text.
const state = computed(() =>
  search.value === typed.value
    ? answer.value
    : 'loading');

function choiceOf(person: SupportPerson) {
  return {
    ...person,
    id: person.userId,
    label: person.displayName,
    subLabel: person.username,
  } as const satisfies PersonChoice & SupportPerson;
}

const people = computed(() =>
  state.value === 'ready'
    ? (found.data.value?.data ?? []).map(choiceOf)
    : []);
const picked = computed(() => props.person && choiceOf(props.person));
</script>

<template>
  <PersonPicker
    v-model:search="search"
    :picked="picked"
    :people="people"
    :state="state"
    :error="found.error.value"
    :input-id="inputId"
    @pick="emit('pick', $event)"
    @retry="found.refetch()"
  />
</template>
