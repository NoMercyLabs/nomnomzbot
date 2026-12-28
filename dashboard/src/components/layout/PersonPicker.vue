<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts" generic="Person extends PersonChoice">
// The one part that picks a person by typing a name. It draws the field, the list and the picked person; the owner
// brings the people that match the typed text (ViewerPicker for a channel, SupportPersonPicker for the admin desk).
// The more slot sits under the list, for a last way to find somebody.
import Cross from '~icons/nnz/cross';
import { computed, nextTick, ref } from 'vue';

import InlineNotice from '@/components/layout/InlineNotice.vue';
import PersonLine from '@/components/layout/PersonLine.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Popover, PopoverAnchor, PopoverContent } from '@/components/ui/popover';
import { Spinner } from '@/components/ui/spinner';
import type { PanelState } from '@/composables/usePanelState';
import { personKey, type PersonChoice } from '@/lib/person';

const props = defineProps<{
  picked: Person | null;
  people: readonly Person[];
  state: PanelState;
  error?: Error | null;
  // The name of the field for a screen reader, when no FieldLabel points at inputId.
  label?: string;
  inputId?: string;
  // What the list holds: its words say "person" or "channel".
  subject?: 'person' | 'channel';
}>();

const words = computed(() => `common.${props.subject ?? 'person'}Picker`);

const emit = defineEmits<{ pick: [person: Person | null]; retry: [] }>();

const search = defineModel<string>('search', { required: true });

const root = ref<HTMLElement | null>(null);
const list = ref<HTMLElement | null>(null);
const listOpen = computed<boolean>(() => search.value.trim() !== '');

// The field and the picked person replace each other, so the focus moves along instead of getting lost.
function pick(person: Person | null): void {
  search.value = '';
  emit('pick', person);

  void nextTick(() =>
    root.value?.querySelector<HTMLElement>('[data-person-clear], [data-person-search]')?.focus());
}

// The list lies outside the form around the field, so Tab does not reach it. The arrow keys do.
function moveFocus(step: 1 | -1): void {
  const stops = [
    root.value?.querySelector<HTMLElement>('[data-person-search]'),
    ...(list.value?.querySelectorAll<HTMLElement>('button') ?? []),
  ];
  const at = stops.findIndex((stop) => stop === document.activeElement);

  stops[at + step]?.focus();
}
</script>

<template>
  <div ref="root">
    <div
      v-if="picked"
      data-person-picked
      class="flex min-h-12 items-center justify-between gap-2 rounded-md border border-input py-1 pr-1 pl-2"
    >
      <PersonLine :person="picked" />
      <Button
        type="button"
        variant="ghost"
        size="icon"
        data-person-clear
        :aria-label="$t(`${words}.clear`)"
        @click="pick(null)"
      >
        <Cross class="size-5" />
      </Button>
    </div>
    <!-- The list opens in a portal: the card around this picker clips anything drawn inside it. -->
    <Popover v-else :open="listOpen">
      <PopoverAnchor as-child>
        <Input
          :id="inputId"
          v-model="search"
          data-person-search
          autocomplete="off"
          :aria-label="label"
          :placeholder="$t(`${words}.placeholder`)"
          @keydown.down.prevent="moveFocus(1)"
        />
      </PopoverAnchor>
      <PopoverContent
        align="start"
        class="max-h-72 w-(--reka-popover-trigger-width) min-w-64 gap-0 overflow-auto p-1"
        @open-auto-focus.prevent
        @escape-key-down="search = ''"
      >
        <div ref="list" @keydown.down.prevent="moveFocus(1)" @keydown.up.prevent="moveFocus(-1)">
          <p
            v-if="state === 'loading'"
            role="status"
            data-person-searching
            class="flex items-center gap-2 px-2 py-1.5 text-sm text-muted-foreground"
          >
            <Spinner aria-hidden="true" />
            {{ $t('common.personPicker.searching') }}
          </p>
          <InlineNotice
            v-else-if="state === 'error'"
            data-person-failed
            tone="error"
            :error="error"
            compact
            class="px-2 py-1.5"
            :on-retry="() => emit('retry')"
          >
            {{ $t('common.personPicker.failed') }}
          </InlineNotice>
          <p
            v-else-if="state === 'empty'"
            role="status"
            data-person-none
            class="px-2 py-1.5 text-sm text-muted-foreground"
          >
            {{ $t(`${words}.none`) }}
          </p>
          <button
            v-for="person in people"
            :key="personKey(person)"
            type="button"
            data-person-option
            class="flex w-full rounded-sm px-2 py-1.5 hover:bg-accent focus-visible:bg-accent"
            @click="pick(person)"
          >
            <PersonLine :person="person" />
          </button>
          <slot name="more" />
        </div>
      </PopoverContent>
    </Popover>
  </div>
</template>
