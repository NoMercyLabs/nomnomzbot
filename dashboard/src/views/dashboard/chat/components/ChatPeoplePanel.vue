<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Who is in chat, grouped by role. It only lists: a picked person opens the Viewer panel.
import { useLocalStorage } from '@vueuse/core';
import { computed, ref, useTemplateRef } from 'vue';
import { useI18n } from 'vue-i18n';
import ChevronDown from '~icons/nnz/chevron-down';
import ChevronRight from '~icons/nnz/chevron-right';

import { useChannelAccess } from '@/api/access';
import EmptyState from '@/components/layout/EmptyState.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import PlatformMark from '@/components/layout/PlatformMark.vue';
import SearchField from '@/components/layout/SearchField.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import TwitchRegrantDialog from '@/components/layout/TwitchRegrantDialog.vue';
import VirtualList from '@/components/layout/VirtualList.vue';
import { Avatar, AvatarFallback, AvatarImage } from '@/components/ui/avatar';
import { Button } from '@/components/ui/button';
import type { PanelState } from '@/composables/usePanelState';
import { useProviderName } from '@/composables/useProviderName';
import { personOn, type PersonRef } from '@/lib/person';

import { shownNameColor, type NameColors } from '../chatDisplay';
import { peopleRows, peopleTotal, type ListedPeople, type PeopleRow, type Person } from '../peopleList';

const props = defineProps<{
  listed: ListedPeople | null;
  people: Person[];
  failed: boolean;
  error?: Error | null;
  channelId: string | null;
  nameColors: NameColors;
}>();

const emit = defineEmits<{ pick: [person: PersonRef]; retry: [] }>();

const { t, locale } = useI18n();
const providerName = useProviderName();
const access = useChannelAccess(() => props.channelId);

const search = ref('');
const field = useTemplateRef<InstanceType<typeof SearchField>>('field');

// The button leaves with the empty state, so the keyboard goes back to the search box.
function clearSearch(): void {
  search.value = '';
  field.value?.focus();
}

const viewersFolded = useLocalStorage<boolean>('nnz.chat.peopleViewersFolded', false);
const guiding = ref(false);

const problem = computed(() => props.listed?.problem ?? null);
const state = computed<PanelState>(() => {
  if (!props.listed)
    return props.failed
      ? 'error'
      : 'loading';

  return props.people.length === 0 && problem.value === null
    ? 'empty'
    : 'ready';
});

const rows = computed<PeopleRow[]>(() =>
  peopleRows(props.people, search.value, viewersFolded.value));
const count = computed<string | undefined>(() => {
  if (state.value !== 'ready')
    return undefined;

  return t('dashboard.chat.people.count', { count: peopleTotal(props.listed, props.people) });
});

const rowKey = (row: PeopleRow): string =>
  row.key;

// A YouTube member or Kick subscriber is not a Twitch subscriber, so the title says who is in the group.
const groupKey = (role: Person['role'], mixed: boolean): string => {
  const name = role === 'Subscriber' && mixed
    ? 'SubscriberMixed'
    : role;

  return `dashboard.chat.people.groups.${name}`;
};

const platforms = computed<string>(() =>
  new Intl.ListFormat(locale.value).format(
    (props.listed?.platformsWithoutList ?? []).map(providerName),
  ));

const missingScopes = [
  {
    scope: 'moderator:read:chatters',
    features: ['chatters'],
    detectedAtRuntime: false,
  },
];
</script>

<template>
  <PanelCard
    class="h-full"
    :title="$t('dashboard.chat.people.title')"
    :description="count"
    pad
    still
    :state="state"
    :empty-text="$t('dashboard.chat.people.empty')"
    :error-text="$t('dashboard.chat.people.error')"
    :error="error"
    @retry="emit('retry')"
  >
    <div class="flex h-full flex-col gap-2">
      <SearchField ref="field" v-model="search" :placeholder="$t('dashboard.chat.people.search')" />
      <InlineNotice v-if="problem" tone="warning" :data-people-problem="problem">
        <p class="text-balance">
          {{
            problem === 'MissingScope'
              ? $t('dashboard.chat.people.missingScope')
              : $t('dashboard.chat.people.signIn')
          }}
        </p>
        <template v-if="access.can('twitch:diagnostics:read')" #action>
          <Button
            variant="outline"
            size="sm"
            @click="guiding = true"
          >
            {{
              problem === 'MissingScope'
                ? $t('dashboard.chat.people.grant')
                : $t('dashboard.chat.people.reconnect')
            }}
          </Button>
        </template>
      </InlineNotice>
      <p
        v-if="platforms"
        data-people-platforms
        class="text-sm text-balance text-muted-foreground"
      >
        {{ $t('dashboard.chat.people.noList', { platforms }) }}
      </p>
      <EmptyState
        v-if="rows.length === 0 && search.trim() !== ''"
        kind="noMatch"
        :query="search.trim()"
        role="status"
        clearable
        @clear="clearSearch"
      />
      <VirtualList
        :items="rows"
        :item-key="rowKey"
        :estimate-size="48"
        :label="$t('dashboard.chat.people.listLabel')"
      >
        <template #default="{ item }">
          <template v-if="item.kind === 'group'">
            <div v-if="item.role === 'Viewer'" class="pt-2">
              <Button
                data-people-group="Viewer"
                data-people-fold
                variant="ghost"
                size="sm"
                class="text-muted-foreground"
                :aria-expanded="!item.folded"
                @click="viewersFolded = !viewersFolded"
              >
                <component
                  :is="item.folded ? ChevronRight : ChevronDown"
                  class="size-4"
                  aria-hidden="true"
                />
                {{ $t('dashboard.chat.people.groups.Viewer') }}
                <span class="tabular-nums">{{ item.count }}</span>
              </Button>
            </div>
            <h3
              v-else
              :data-people-group="item.role"
              class="flex items-center gap-2 px-3 pt-3 pb-1 text-sm font-medium text-muted-foreground"
            >
              {{ $t(groupKey(item.role, item.mixed)) }}
              <span class="tabular-nums">{{ item.count }}</span>
            </h3>
          </template>
          <div v-else :data-person="item.person.name" class="px-1 py-0.5">
            <SummaryRow
              pick
              truncate
              :title="item.person.name"
              :detail="item.person.pronouns ?? undefined"
              @click="emit('pick', personOn(item.person.provider, item.person.userId))"
            >
              <template #leading>
                <Avatar class="size-8">
                  <AvatarImage v-if="item.person.pictureUrl" :src="item.person.pictureUrl" alt="" />
                  <AvatarFallback>{{ item.person.name.slice(0, 2).toUpperCase() }}</AvatarFallback>
                </Avatar>
              </template>
              <template #title>
                <span :style="{ color: shownNameColor(item.person.color, nameColors) }">{{
                  item.person.name
                }}</span>
              </template>
              <template #end>
                <PlatformMark
                  v-if="item.person.provider !== 'twitch'"
                  :platform="item.person.provider"
                />
              </template>
            </SummaryRow>
          </div>
        </template>
      </VirtualList>
    </div>
  </PanelCard>
  <TwitchRegrantDialog
    v-if="problem && access.can('twitch:diagnostics:read')"
    v-model:open="guiding"
    :scopes="problem === 'MissingScope' ? missingScopes : []"
    :connect="problem === 'SignIn' ? 'again' : undefined"
    @approved="emit('retry')"
  />
</template>
