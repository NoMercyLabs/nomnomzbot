<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Picks one person the bot knows by typing a name. The bot answers with real people; there is no free id field.
import Cross from '~icons/nnz/cross';
import { computed, ref } from 'vue';

import { useViewerSearch, type ViewerOption } from '@/api/community';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PlatformMark from '@/components/layout/PlatformMark.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Popover, PopoverAnchor, PopoverContent } from '@/components/ui/popover';
import { Spinner } from '@/components/ui/spinner';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { personKey } from '@/lib/person';

defineProps<{ picked: ViewerOption | null; label: string }>();

const emit = defineEmits<{ pick: [person: ViewerOption | null] }>();

const { channelId } = useCurrentChannel();
const search = ref('');
const found = useViewerSearch(channelId, search);
const state = usePanelState(found, (list: ViewerOption[]) =>
  list.length === 0);
const people = computed<ViewerOption[]>(() =>
  state.value === 'ready'
    ? found.data.value ?? []
    : []);
const listOpen = computed<boolean>(() => search.value.trim() !== '');

function choose(person: ViewerOption): void {
  search.value = '';
  emit('pick', person);
}
</script>

<template>
  <div class="relative max-w-64 min-w-44 flex-1 max-md:max-w-none max-md:flex-none">
    <div v-if="picked" data-person-picked class="flex min-h-9 items-center justify-between gap-2 rounded-md border px-3 text-sm">
      <span class="flex min-w-0 items-center gap-1.5">
        <span class="truncate">{{ picked.label }}</span>
        <PlatformMark :platform="picked.platform" />
      </span>
      <Button variant="ghost" size="icon" :aria-label="$t('dashboard.settings.permissions.person.clear')" @click="emit('pick', null)">
        <Cross class="size-5" />
      </Button>
    </div>
    <!-- The list opens in a portal: the card around this picker clips anything drawn inside it. -->
    <Popover v-else :open="listOpen">
      <PopoverAnchor as-child>
        <Input v-model="search" data-person-search :aria-label="label" :placeholder="$t('dashboard.settings.permissions.person.placeholder')" />
      </PopoverAnchor>
      <PopoverContent
        align="start"
        class="max-h-56 w-(--reka-popover-trigger-width) min-w-64 gap-0 overflow-auto p-1"
        @open-auto-focus.prevent
      >
        <p
          v-if="state === 'loading'"
          role="status"
          data-person-searching
          class="flex items-center gap-2 px-2 py-1.5 text-sm text-muted-foreground"
        >
          <Spinner aria-hidden="true" />
          {{ $t('dashboard.settings.permissions.person.searching') }}
        </p>
        <InlineNotice
          v-else-if="state === 'error'"
          data-person-failed
          tone="error"
          :error="found.error.value"
          compact
          class="px-2 py-1.5"
          :on-retry="() => void found.refetch()"
        >
          {{ $t('dashboard.settings.permissions.person.failed') }}
        </InlineNotice>
        <p
          v-else-if="state === 'empty'"
          role="status"
          data-person-none
          class="px-2 py-1.5 text-sm text-muted-foreground"
        >
          {{ $t('dashboard.settings.permissions.person.none') }}
        </p>
        <button
          v-for="person in people"
          :key="personKey(person)"
          type="button"
          data-person-option
          class="flex w-full flex-col rounded-sm px-2 py-1.5 text-left text-sm hover:bg-accent"
          @click="choose(person)"
        >
          <span class="flex items-center gap-1.5">
            <span class="min-w-0 wrap-break-word">{{ person.label }}</span>
            <PlatformMark :platform="person.platform" />
          </span>
          <span class="text-xs text-muted-foreground">{{ person.subLabel }}</span>
        </button>
      </PopoverContent>
    </Popover>
  </div>
</template>
