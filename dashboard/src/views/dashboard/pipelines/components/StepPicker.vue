<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A step setting that names something the bot knows (a voice, a viewer, a sound, a reward): the bot lists and
// searches them, an item it cannot use now says why, and the typed text can be kept as is, so a setting can
// also be a word that fills in from the run. A source the bot cannot reach says so instead of an empty list.
import ChevronDown from '~icons/nnz/chevron-down';
import Check from '~icons/nnz/check';
import Edit from '~icons/nnz/edit';
import { refDebounced } from '@vueuse/core';
import { computed, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';

import {
  usePipelineOption,
  usePipelineOptions,
  type OptionContext,
  type PickerKind,
} from '@/api/pipelines';
import CommandSearch from '@/components/layout/CommandSearch.vue';
import { Avatar, AvatarImage } from '@/components/ui/avatar';
import { Button } from '@/components/ui/button';
import {
  Command,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
} from '@/components/ui/command';
import { Popover, PopoverContent, PopoverTrigger } from '@/components/ui/popover';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { ensureWords } from '@/i18n';

import AssetUpload from './AssetUpload.vue';
import { pipelineWords } from './stepWords';

void ensureWords(pipelineWords);

const props = defineProps<{
  id: string;
  kind: PickerKind;
  value: string;
  required: boolean;
  // The step's other choice settings (provider = youtube): a list narrows by them.
  context?: OptionContext;
}>();

const emit = defineEmits<{ change: [value: string | undefined] }>();

const { channelId } = useCurrentChannel();
const { can } = useCan();
const route = useRoute();
const router = useRouter();
const open = ref(false);
const search = ref('');
const asked = refDebounced(search, 250);
const asking = computed(() =>
  props.context ?? {});
const options = usePipelineOptions(channelId, () =>
  props.kind, asked, asking);

const list = computed(() =>
  options.data.value);
const items = computed(() =>
  list.value?.items ?? []);

// A list the bot could not read is an ordinary answer and is kept like one, so opening asks for it again.
watch(open, (opened: boolean): void => {
  if (opened && list.value?.sourceAvailable === false) {
    void options.refetch();
  }
});

const listed = computed(() =>
  items.value.find((option) =>
    option.value === props.value));
// A saved choice beyond the first page: the bot looks up that one item, so the button shows its name.
const named = usePipelineOption(channelId, () =>
  props.kind, () =>
  listed.value || options.isPending.value
    ? null
    : props.value, asking);
const chosen = computed(() =>
  listed.value ?? named.data.value ?? undefined);
// A saved name the bot could read the list for but did not find in it (a scene removed from OBS). It stays as
// saved; a template ({user.name}) is never flagged.
const missing = computed(() =>
  list.value?.sourceAvailable === true &&
  props.value !== '' &&
  !props.value.includes('{') &&
  named.data.value === null &&
  !chosen.value);
// The bot searches, so the answer decides "nothing matches": the Command only recounts when the text changes,
// before the bot's rows arrive.
const noMatch = computed(() =>
  asked.value.trim() !== '' && !options.isFetching.value && items.value.length === 0);
const typedIsOption = computed(() =>
  items.value.some((option) =>
    option.value === search.value || option.label === search.value));

// A chosen script opens in the script editor. The address carries this page, with its open step, as the way
// back, so the editor's back link returns to the same step.
const canEditScript = computed(() =>
  props.kind === 'script' && props.value !== '' && can('code:script:author'));

function editScript(): void {
  void router.push({
    name: 'dashboard-scripts',
    query: { script: props.value, back: route.fullPath },
  });
}

// The next open starts on the full list again, not on the last search.
function choose(value: string | undefined): void {
  open.value = false;
  search.value = '';
  emit('change', value);
}
</script>

<template>
  <div class="flex items-center gap-2">
    <Popover v-model:open="open">
      <PopoverTrigger as-child>
        <Button
          :id="id"
          type="button"
          variant="outline"
          role="combobox"
          :aria-expanded="open"
          class="group min-w-0 flex-1 justify-between font-normal"
        >
          <span class="flex min-w-0 items-center gap-2">
            <Avatar v-if="chosen?.imageUrl" class="size-5">
              <AvatarImage :src="chosen.imageUrl" alt="" />
            </Avatar>
            <span class="truncate" :class="value === '' && 'text-muted-foreground'">
              {{ chosen?.label ?? (value || $t('dashboard.pipelines.workbench.inspector.notSet')) }}
            </span>
            <span v-if="missing" data-picker-missing class="shrink-0 text-xs text-muted-foreground">
              {{ $t('dashboard.pipelines.workbench.picker.missing') }}
            </span>
          </span>
          <ChevronDown
            class="text-muted-foreground transition-transform group-data-[state=open]:rotate-180 motion-reduce:transition-none"
            aria-hidden="true"
          />
        </Button>
      </PopoverTrigger>
      <PopoverContent align="start" class="w-(--reka-popover-trigger-width) min-w-64 p-0">
        <Command>
          <CommandSearch v-model="search">
            <CommandInput :placeholder="$t('dashboard.pipelines.workbench.picker.find')" />
          </CommandSearch>
          <CommandList>
            <p v-if="list && !list.sourceAvailable" data-picker-unavailable class="m-0 px-3 py-2 text-sm text-muted-foreground">
              {{ list.unavailableReason || $t('dashboard.pipelines.workbench.picker.unavailable') }}
            </p>
            <p v-if="noMatch" data-picker-none class="m-0 py-6 text-center text-sm">
              {{ $t('dashboard.pipelines.workbench.picker.noMatch') }}
            </p>
            <CommandGroup>
              <CommandItem
                v-for="option in items"
                :key="option.value"
                :data-picker-option="option.value"
                :value="`${option.label} ${option.secondaryText ?? ''} ${option.value}`"
                :disabled="!!option.reason"
                @select="choose(option.value)"
              >
                <Avatar v-if="option.imageUrl" class="size-6">
                  <AvatarImage :src="option.imageUrl" alt="" />
                </Avatar>
                <span class="flex min-w-0 flex-1 flex-col">
                  <span class="truncate">{{ option.label }}</span>
                  <span v-if="option.reason || option.secondaryText" class="truncate text-xs text-muted-foreground">
                    {{ option.reason || option.secondaryText }}
                  </span>
                </span>
                <Check v-if="option.value === value" aria-hidden="true" />
              </CommandItem>
              <CommandItem
                v-if="search.trim() !== '' && !typedIsOption"
                data-picker-typed
                :value="search"
                @select="choose(search.trim())"
              >
                {{ $t('dashboard.pipelines.workbench.picker.useTyped', { text: search.trim() }) }}
              </CommandItem>
              <CommandItem
                v-if="!required && value !== '' && search === ''"
                data-picker-clear
                value="clear"
                @select="choose(undefined)"
              >
                {{ $t('dashboard.pipelines.workbench.picker.clear') }}
              </CommandItem>
            </CommandGroup>
          </CommandList>
        </Command>
      </PopoverContent>
    </Popover>
    <Button
      v-if="canEditScript"
      data-picker-edit
      type="button"
      variant="outline"
      @click="editScript"
    >
      <Edit aria-hidden="true" />
      {{ $t('dashboard.pipelines.workbench.picker.editScript') }}
    </Button>
  </div>
  <AssetUpload v-if="kind === 'asset' && can('sounds:write')" @uploaded="choose($event)" />
</template>
