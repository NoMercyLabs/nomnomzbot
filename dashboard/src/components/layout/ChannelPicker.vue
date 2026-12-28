<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Picks one active channel this bot serves by name, for any signed-in person. The pick carries the channel id.
import { computed } from 'vue';

import { useChannelDirectory, type PublicChannel } from '@/api/channels';
import PersonPicker from '@/components/layout/PersonPicker.vue';
import { usePanelState } from '@/composables/usePanelState';
import { usePickerSearch } from '@/composables/usePickerSearch';
import type { PersonChoice } from '@/lib/person';

const props = defineProps<{
  picked: PersonChoice | null;
  label?: string;
  inputId?: string;
  // A channel that makes no sense as a pick, such as the one that sends the invite.
  exclude?: string | null;
}>();

const emit = defineEmits<{ pick: [channel: PersonChoice | null] }>();

const { search, asked, waiting } = usePickerSearch();
const found = useChannelDirectory(() => asked.value.trim());

// The directory also lists Twitch channels this bot does not serve; those have no channel id here.
const reachable = (list: readonly PublicChannel[]): PublicChannel[] =>
  list.filter((channel) => channel.onBot && channel.id !== props.exclude);

const answer = usePanelState(found, (list: PublicChannel[]) =>
  reachable(list).length === 0);
const state = computed(() =>
  waiting.value
    ? 'loading'
    : answer.value);

const channels = computed<PersonChoice[]>(() =>
  state.value === 'ready'
    ? reachable(found.data.value ?? []).map((channel) => ({
        platform: channel.provider,
        id: channel.id,
        label: channel.displayName,
        subLabel: channel.login,
        imageUrl: channel.profileImageUrl ?? null,
      }))
    : []);
</script>

<template>
  <PersonPicker
    v-model:search="search"
    subject="channel"
    :picked="picked"
    :people="channels"
    :state="state"
    :error="found.error.value"
    :label="label"
    :input-id="inputId"
    @pick="emit('pick', $event)"
    @retry="found.refetch()"
  />
</template>
