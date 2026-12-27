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
import Cross from '~icons/nnz/cross';
import { computed, ref } from 'vue';

import { useSupportPeople, type SupportPerson } from '@/api/adminSupport';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';

const props = defineProps<{
  person: SupportPerson | null;
  inputId: string;
  reason: string;
}>();

const emit = defineEmits<{ pick: [person: SupportPerson | null] }>();

const search = ref('');
const typed = refDebounced(search, 300);
const found = useSupportPeople(typed, () => props.reason);
const options = computed<SupportPerson[]>(() => found.data.value?.data ?? []);
const asking = computed(() => search.value.trim() !== '' && typed.value.trim() !== '');

function choose(person: SupportPerson): void {
  search.value = '';
  emit('pick', person);
}
</script>

<template>
  <div>
    <div
      v-if="person"
      data-person-picked
      class="flex min-h-9 items-center justify-between gap-2 rounded-md border border-input px-3 text-sm"
    >
      <span class="truncate">{{ person.displayName }}</span>
      <Button
        variant="ghost"
        size="icon"
        data-person-clear
        :aria-label="$t('dashboard.admin.person.clear')"
        @click="emit('pick', null)"
      >
        <Cross class="size-5" />
      </Button>
    </div>
    <template v-else>
      <Input
        :id="inputId"
        v-model="search"
        data-person-search
        autocomplete="off"
        :placeholder="$t('dashboard.admin.person.placeholder')"
      />
      <InlineNotice v-if="found.isError.value" tone="error" compact class="mt-1.5">
        {{ $t('dashboard.admin.person.failed') }}
      </InlineNotice>
      <ul
        v-else-if="asking && options.length > 0"
        class="mt-1.5 max-h-56 w-full overflow-auto rounded-md border bg-popover p-1 text-popover-foreground"
      >
        <li v-for="option in options" :key="option.userId">
          <button
            type="button"
            data-person-option
            class="flex w-full flex-col rounded-sm px-2 py-1.5 text-left text-sm hover:bg-accent hover:text-accent-foreground"
            @click="choose(option)"
          >
            <span>{{ option.displayName }}</span>
            <span class="text-xs text-muted-foreground">{{ option.username }}</span>
          </button>
        </li>
      </ul>
      <p
        v-else-if="asking && found.isSuccess.value"
        class="mt-1.5 text-sm text-muted-foreground"
      >
        {{ $t('dashboard.admin.person.none') }}
      </p>
    </template>
  </div>
</template>
