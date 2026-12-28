<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Picks one person for the channel by name: everyone the bot knows, and on Twitch also a person it never saw.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  TwitchUserNotFoundError,
  useTwitchLookup,
  useViewerSearch,
  type ViewerOption,
} from '@/api/community';
import PersonPicker from '@/components/layout/PersonPicker.vue';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { useProviderName } from '@/composables/useProviderName';
import { merge } from '@/lib/array';
import { claimError } from '@/lib/errors';

const props = defineProps<{
  picked: ViewerOption | null;
  label?: string;
  inputId?: string;
  // Set where the action reaches one platform only: the list then holds nobody from another one.
  platform?: string;
  // Takes a typed account id too, for a person no name finds any more (a renamed or suspended account).
  allowId?: boolean;
  // Stands in one row with other controls; without it the picker fills the width of its form.
  inRow?: boolean;
}>();

const emit = defineEmits<{ pick: [person: ViewerOption | null] }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const platformName = useProviderName();
const search = ref('');
const name = computed<string>(() => search.value.trim().replace(/^@/, ''));
const found = useViewerSearch(channelId, name);
const lookup = useTwitchLookup(channelId);

const reachable = (list: readonly ViewerOption[]): ViewerOption[] =>
  list.filter((person) => props.platform === undefined || person.platform === props.platform);

const state = usePanelState(found, (list: ViewerOption[]) =>
  reachable(list).length === 0);
const hits = computed<ViewerOption[]>(() =>
  state.value === 'ready'
    ? reachable(found.data.value ?? [])
    : []);

// Twitch and Kick number their accounts; a YouTube channel id is UC and 22 characters.
const typedId = computed<ViewerOption[]>(() => {
  const platform = props.platform ?? 'twitch';
  const shape = platform === 'youtube'
    ? /^UC[\w-]{22}$/
    : /^\d+$/;

  const isHit = hits.value.some((person) => person.id === name.value);

  if (!props.allowId || !shape.test(name.value) || isHit)
    return [];

  return [{
    id: name.value,
    label: name.value,
    subLabel: t('common.personPicker.typedId', { platform: platformName(platform) }),
    inChannel: false,
    platform,
  }];
});
const people = computed(() => merge(hits.value, typedId.value));

const login = computed<string>(() => name.value.toLowerCase());
const canLookUp = computed<boolean>(() =>
  (props.platform ?? 'twitch') === 'twitch' &&
  (state.value === 'ready' || state.value === 'empty') &&
  /^\w{1,25}$/.test(login.value) &&
  !hits.value.some((person) =>
    person.platform === 'twitch' && person.subLabel.toLowerCase() === login.value));
const notOnTwitch = computed<boolean>(() =>
  lookup.error.value instanceof TwitchUserNotFoundError && lookup.variables.value === login.value);

async function lookUp(): Promise<void> {
  try {
    const person = await lookup.mutateAsync(login.value);

    search.value = '';

    emit('pick', {
      id: person.id,
      label: person.displayName,
      subLabel: person.login,
      imageUrl: person.profileImageUrl,
      inChannel: false,
      platform: 'twitch',
    });
  } catch (error) {
    // The list says "no such account" itself. Any other failure keeps the default toast with its reason.
    if (error instanceof TwitchUserNotFoundError) {
      claimError(error);
    }
  }
}
</script>

<template>
  <PersonPicker
    v-model:search="search"
    :class="inRow ? 'max-w-64 min-w-44 flex-1 max-md:max-w-none max-md:flex-none' : ''"
    :picked="picked"
    :people="people"
    :state="state"
    :error="found.error.value"
    :label="label"
    :input-id="inputId"
    @pick="emit('pick', $event)"
    @retry="found.refetch()"
  >
    <template v-if="canLookUp" #more>
      <p v-if="notOnTwitch" role="alert" data-person-not-on-twitch class="px-2 py-1.5 text-sm text-muted-foreground">
        {{ $t('common.personPicker.notOnTwitch', { login }) }}
      </p>
      <Button
        v-else
        type="button"
        variant="ghost"
        size="sm"
        data-person-lookup
        class="w-full justify-start px-2!"
        :loading="lookup.isPending.value"
        @click="lookUp"
      >
        <span class="truncate">{{ $t('common.personPicker.lookUp', { login }) }}</span>
      </Button>
    </template>
  </PersonPicker>
</template>
