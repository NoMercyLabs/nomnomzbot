<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The People page: a list of everyone the bot has seen, tabs by role, and one person beside it.
// Subscribers come from Twitch (a gifted one names the gifter); Regulars from the bot's own stream counts.
// The person in view is the platform and id in ?u=, so a link opens them; an old link holds a login.
// Typing asks the bot for every known user in any channel and shows name and avatar only. Enter or a
// click opens the person in the same profile view the dialog shows.
// A button looks a name up live on Twitch for someone the bot has never seen.
import { refDebounced } from '@vueuse/core';
import { computed, ref, watchEffect } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  TwitchUserNotFoundError,
  useTwitchLookup,
  useViewerSearch,
  type ViewerOption,
} from '@/api/community';
import {
  useCommunityList,
  type CommunityPage,
  type CommunityRow,
  type CommunitySort,
} from '@/api/people';
import { useYouTubeMembers } from '@/api/youtubeMembers';
import DetailEditorPane from '@/components/layout/DetailEditorPane.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import ListDetail from '@/components/layout/ListDetail.vue';
import { claimError } from '@/lib/errors';
import { compareText } from '@/lib/order';
import PageHeader from '@/components/layout/PageHeader.vue';
import PageTabs from '@/components/layout/PageTabs.vue';
import type { ProfilePreview } from '@/components/layout/profile/ProfileHeader.vue';
import ProfileView from '@/components/layout/profile/ProfileView.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import type { PanelState } from '@/composables/usePanelState';
import ListPanel from '@/components/layout/ListPanel.vue';
import ListSort from '@/components/layout/ListSort.vue';
import { useScreenFrom } from '@/composables/useLayout';
import { useListSortControl } from '@/composables/useListSort';
import VirtualList from '@/components/layout/VirtualList.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { useQueryPane } from '@/composables/useQueryPane';
import { useTabbedPage, type TabSpec } from '@/composables/useTabbedPage';
import { merge } from '@/lib/array';
import {
  isSamePerson,
  parsePersonKey,
  personKey,
  personOn,
  type PersonRef,
} from '@/lib/person';

import Cross from '~icons/nnz/cross';

import PersonRow from './components/PersonRow.vue';
import SearchResultRow from './components/SearchResultRow.vue';
import YouTubeMembers from './components/YouTubeMembers.vue';

// The light row a search hit or a Twitch lookup gives: name, avatar and login, nothing heavier.
type Seed = {
  id: string;
  login: string;
  displayName: string;
  profileImageUrl: string | null;
};

const SEARCH_PAUSE_MS = 250;
const NEW_WINDOW_DAYS = 90;
const ROW_HEIGHT = 56;
const TAB_VALUES = ['all', 'moderator', 'vip', 'subscriber', 'regular', 'new', 'youtube'] as const;

type PeopleTab = (typeof TAB_VALUES)[number];
type PeopleSort = 'recent' | 'alphabetical';
// The bot orders all, moderator and regular lists itself; Twitch-paged and VIP lists are ordered here.
const CLIENT_SORTED = ['vip', 'subscriber'] as const satisfies readonly PeopleTab[];

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();

// The bot hands rows over last seen first; A to Z asks the bot for name order.
const sort = useListSortControl<PeopleSort>('people', () => [
  {
    value: 'recent',
    label: t('listSort.keys.lastSeen'),
    newestFirst: true,
  },
  { value: 'alphabetical', label: t('listSort.keys.name') },
]);
const serverSort = computed<CommunitySort>(() =>
  sort.key.value === 'alphabetical'
    ? 'name'
    : 'last_seen',
);

const everyone = useCommunityList(channelId, 'all', '', serverSort, sort.direction);
const moderators = useCommunityList(channelId, 'moderator', '', serverSort, sort.direction);
const vips = useCommunityList(channelId, 'vip', '');
const subscribers = useCommunityList(channelId, 'subscriber', '');
const regulars = useCommunityList(channelId, 'regular', '', serverSort, sort.direction);
// YouTube members are YouTube channels, not people the bot knows, so they get their own panel and no profile.
const youTubeMembers = useYouTubeMembers(channelId);
const youTubeTotal = computed<number | undefined>(() => {
  const first = youTubeMembers.data.value?.pages[0];

  return first?.access === 'allowed'
    ? Number(first.total)
    : undefined;
});

const search = ref('');
const pausedSearch = refDebounced(search, SEARCH_PAUSE_MS);
const typed = computed<string>(() => search.value.trim());
const searching = computed<boolean>(() => typed.value !== '');
const found = useViewerSearch(channelId, () =>
  pausedSearch.value.trim());
const lookup = useTwitchLookup(channelId);
const seed = ref<Seed | null>(null);
const lookupMissing = ref('');

function rowsOf(query: typeof everyone): CommunityRow[] | undefined {
  return query.data.value?.pages.flatMap((page: CommunityPage) => page.rows);
}

function totalOf(query: typeof everyone): number | undefined {
  return query.data.value?.pages[0]?.total ?? undefined;
}

const specs = () => [
  {
    value: 'all',
    label: t('dashboard.people.tabs.all'),
    count: totalOf(everyone),
  },
  {
    value: 'moderator',
    label: t('dashboard.people.tabs.moderator'),
    count: totalOf(moderators),
  },
  {
    value: 'vip',
    label: t('dashboard.people.tabs.vip'),
    count: totalOf(vips),
  },
  {
    value: 'subscriber',
    label: t('dashboard.people.tabs.subscriber'),
    count: totalOf(subscribers),
  },
  {
    value: 'regular',
    label: t('dashboard.people.tabs.regular'),
    count: totalOf(regulars),
  },
  { value: 'new', label: t('dashboard.people.tabs.new') },
  {
    value: 'youtube',
    label: t('dashboard.people.tabs.youtube'),
    count: youTubeTotal.value,
  },
] as const satisfies readonly TabSpec<PeopleTab>[];
const { tabs, view } = useTabbedPage(TAB_VALUES, specs);

const activeQuery = computed<typeof everyone>(() => {
  if (view.value === 'moderator')
    return moderators;

  if (view.value === 'vip')
    return vips;

  if (view.value === 'subscriber')
    return subscribers;

  if (view.value === 'regular')
    return regulars;

  return everyone;
});

// The list reached its end: fetch the next page, so everyone known to the channel is a scroll away.
function loadMore(): void {
  const query = activeQuery.value;

  if (query.hasNextPage.value && !query.isFetchingNextPage.value) {
    void query.fetchNextPage();
  }
}

// Someone the bot never observed has no first-seen moment, so they are not new.
function isNew(row: CommunityRow): boolean {
  if (!row.firstSeen)
    return false;

  return Date.now() - new Date(row.firstSeen).getTime() <= NEW_WINDOW_DAYS * 24 * 60 * 60 * 1000;
}

const tabRows = computed<CommunityRow[] | undefined>(() => {
  const rows = rowsOf(activeQuery.value);

  return view.value === 'new'
    ? rows?.filter(isNew)
    : rows;
});

// The sort orders the tab list; the YouTube members panel and a typed search have their own order.
const tablet = useScreenFrom('tablet');
const sortShown = computed<boolean>(() => view.value !== 'youtube' && !searching.value);

const sortsHere = computed<boolean>(() => CLIENT_SORTED.some((tab) => tab === view.value));

function bySeen(a: CommunityRow, b: CommunityRow): number {
  return Date.parse(a.lastSeen ?? '') - Date.parse(b.lastSeen ?? '');
}

function byName(a: CommunityRow, b: CommunityRow): number {
  return compareText(a.displayName, b.displayName);
}

const visible = computed<readonly CommunityRow[] | undefined>(() => {
  if (!tabRows.value || !sortsHere.value)
    return tabRows.value;

  const sign = sort.direction.value === 'asc'
    ? 1
    : -1;

  if (sort.key.value === 'alphabetical')
    return [...tabRows.value].sort((a, b) => sign * byName(a, b));

  // Never-seen people come after everyone the bot has seen, in both directions.
  const seen = tabRows.value.filter((row) => row.lastSeen);
  const never = tabRows.value.filter((row) => !row.lastSeen);

  return merge(seen.sort((a, b) => sign * bySeen(a, b)), never);
});

// Any order but the last seen first needs every page of a list the bot cannot order.
watchEffect(() => {
  if (sortsHere.value && (sort.key.value === 'alphabetical' || sort.direction.value === 'asc')) {
    loadMore();
  }
});

// Hits of an older keystroke never show under newer text.
const hits = computed(() =>
  pausedSearch.value.trim() === typed.value
    ? found.data.value
    : undefined,
);

const tabState = usePanelState(
  {
    data: visible,
    isPending: computed<boolean>(() => activeQuery.value.isPending.value),
    isError: computed<boolean>(() => activeQuery.value.isError.value),
  },
  (rows: readonly CommunityRow[]) => rows.length === 0,
);
const searchState = usePanelState(
  {
    data: hits,
    isPending: found.isPending,
    isError: found.isError,
  },
  (options: ViewerOption[]) => options.length === 0,
);
const listState = computed<PanelState>(() =>
  searching.value
    ? searchState.value
    : tabState.value,
);

const emptyText = computed<string>(() => {
  if (view.value === 'subscriber')
    return t('dashboard.people.list.noSubscribers');

  if (view.value === 'regular')
    return t('dashboard.people.list.noRegulars');

  if (searching.value)
    return t('dashboard.people.noMatch', { query: typed.value });

  return t('dashboard.people.list.empty');
});

// A search that finds nobody is noMatch; a subscriber or regular tab with nobody is filtered; else nobody yet.
const emptyKind = computed<'none' | 'noMatch' | 'filtered'>(() => {
  if (view.value === 'subscriber' || view.value === 'regular')
    return 'filtered';

  return searching.value
    ? 'noMatch'
    : 'none';
});

const hint = computed<string>(() => t(`dashboard.people.hints.${view.value}`));
// The bot knows how many people a tab holds before every page is loaded; New is counted from what is loaded.
const listTotal = computed<number>(() => {
  const known = view.value === 'new'
    ? undefined
    : totalOf(activeQuery.value);

  return known ?? visible.value?.length ?? 0;
});
const count = computed<string | undefined>(() => {
  if (listState.value !== 'ready')
    return undefined;

  const total = searching.value
    ? (hits.value?.length ?? 0)
    : listTotal.value;

  return t('dashboard.people.count', { count: total });
});

// The person in ?u= can sit in any loaded list (a moderator is also in All), so look in every loaded one.
const pane = useQueryPane('u', ['tab']);
const asked = computed<string>(() => pane.id.value ?? '');
const askedPerson = computed(() => parsePersonKey(asked.value));

// An old link holds a login, and it meant the Twitch person with that login.
function isAsked(row: CommunityRow): boolean {
  return askedPerson.value
    ? isSamePerson(row, askedPerson.value)
    : row.platform === 'twitch' && row.username.toLowerCase() === asked.value.toLowerCase();
}

const loadedRow = computed<CommunityRow | null>(() => {
  if (asked.value === '')
    return null;

  const loaded: CommunityRow[] = [everyone, moderators, vips, subscribers, regulars].flatMap(
    (query) => rowsOf(query) ?? [],
  );

  return loaded.find(isAsked) ?? null;
});

// A login in ?u= is "not found" only after every list has finished loading; until then the pane is loading.
const listsPending = computed<boolean>(() =>
  [everyone, moderators, vips, subscribers, regulars].some((query) => query.isPending.value));
const detailState = computed<PanelState>(() =>
  asked.value !== '' && listsPending.value
    ? 'loading'
    : 'empty');

// A seeded person that is not in a loaded list: the full record is asked for only now, never while typing.
const seedInView = computed<Seed | null>(() =>
  loadedRow.value === null && seed.value && personKey(personOn('twitch', seed.value.id)) === asked.value
    ? seed.value
    : null,
);
// The person in view: a key in ?u= names them at once, a login only once a list holds its row.
const selected = computed<PersonRef | null>(() => askedPerson.value ?? loadedRow.value);
const selectedKey = computed(() => personKey(selected.value));
const preview = computed<ProfilePreview | null>(() => {
  const from = seedInView.value;

  if (loadedRow.value || !from)
    return loadedRow.value;

  return {
    displayName: from.displayName,
    username: from.login,
    profileImageUrl: from.profileImageUrl,
  };
});

// Another person opens on their Overview: the tab of the last one belongs to them.
function pick(row: CommunityRow): void {
  pane.open(personKey(row));
}

// The search and the live lookup both find Twitch people only.
function open(from: Seed): void {
  seed.value = from;

  const person = personOn('twitch', from.id);

  pane.open(personKey(person));
}

function openOption(option: ViewerOption): void {
  open({
    id: option.id,
    login: option.subLabel.replace(/^@/, ''),
    displayName: option.label,
    profileImageUrl: option.imageUrl ?? null,
  });
}

function openFirstHit(): void {
  const first = hits.value?.[0];

  if (first) {
    openOption(first);
  }
}

async function lookUp(): Promise<void> {
  const login = typed.value.replace(/^@/, '');

  lookupMissing.value = '';

  try {
    const person = await lookup.mutateAsync(login);

    open({
      id: person.id,
      login: person.login,
      displayName: person.displayName,
      profileImageUrl: person.profileImageUrl ?? null,
    });
  } catch (error: unknown) {
    if (error instanceof TwitchUserNotFoundError) {
      claimError(error);
      lookupMissing.value = login;
    }
  }
}

</script>

<template>
  <PageHeader :title="$t('dashboard.people.title')">
    <template #bar>
      <!-- Like Commands: the sort leads the bar over the list; where it sorts nothing it is hidden but keeps its
           room, so the tabs never move. On a phone it stays in the list's own head. -->
      <ListSort
        v-if="tablet"
        v-bind="sort.control.value"
        :class="{ invisible: !sortShown }"
        :inert="!sortShown"
      />
      <PageTabs :tabs="tabs" />
    </template>
  </PageHeader>
  <template v-if="view === 'youtube'">
    <YouTubeMembers v-if="can('community:read')" />
  </template>
  <ListDetail v-else :show-detail="asked !== ''">
    <template #list>
      <ListPanel
        v-model="search"
        class="min-h-80 flex-1"
        :title="$t('dashboard.people.list.title')"
        :placeholder="$t('dashboard.people.search')"
        :count="count"
        :description="hint"
        :state="listState"
        :empty-text="emptyText"
        :empty-kind="emptyKind"
        :error-text="$t('dashboard.people.list.error')"
        @retry="searching ? found.refetch() : activeQuery.refetch()"
        @enter="openFirstHit"
      >
        <template #actions>
          <ListSort v-if="sortShown && !tablet" v-bind="sort.control.value" />
        </template>
        <div v-if="searching" class="grid gap-0.5">
          <SearchResultRow
            v-for="option in hits ?? []"
            :key="option.id"
            :option="option"
            :selected="personKey(personOn('twitch', option.id)) === selectedKey"
            @pick="openOption(option)"
          />
        </div>
        <VirtualList
          v-else
          class="h-full"
          :items="visible ?? []"
          :item-key="(row: CommunityRow) => personKey(row)"
          :estimate-size="ROW_HEIGHT"
          :label="$t('dashboard.people.list.label')"
          @end="loadMore"
        >
          <template #default="{ item }">
            <PersonRow
              :person="item"
              :selected="personKey(item) === selectedKey"
              @pick="pick(item)"
            />
          </template>
        </VirtualList>
        <template v-if="searching" #footer>
          <Button variant="outline" size="sm" :disabled="lookup.isPending.value" @click="lookUp">
            {{ $t("dashboard.people.lookup.button") }}
          </Button>
          <p v-if="lookupMissing !== ''" role="alert" class="text-sm text-muted-foreground">
            {{ $t("dashboard.people.lookup.notFound", { login: lookupMissing }) }}
          </p>
          <InlineNotice v-else-if="lookup.isError.value" tone="error" compact>
            {{ $t("dashboard.people.lookup.error") }}
          </InlineNotice>
        </template>
      </ListPanel>
    </template>
    <template #detail>
      <!-- On a phone the profile grows with its content and the page scrolls once; beside the list it scrolls inside
           its card. -->
      <!-- A login in ?u= is "loading" until every list has answered, so it is never called missing too early. -->
      <PanelCard
        v-if="selected === null && detailState === 'loading'"
        class="flex-1"
        :title="$t('dashboard.people.detail.title')"
        state="loading"
      />
      <DetailEditorPane
        v-else
        :open="asked !== ''"
        :missing="selected === null"
        :idle-title="$t('dashboard.people.detail.idleTitle')"
        :idle-text="$t('dashboard.people.detail.pick')"
        :missing-text="$t('dashboard.people.detail.notFound', { login: asked })"
        :back-label="$t('dashboard.people.back')"
        @back="pane.close()"
      >
        <!-- On a phone the profile grows with its content and the page scrolls once; beside the list it scrolls
             inside its card. -->
        <div
          v-if="selected"
          data-person-detail
          class="relative flex flex-1 flex-col border-y bg-card md:min-h-0 md:overflow-hidden md:rounded-xl md:border"
        >
          <!-- A phone has the Back link above; beside the list the profile closes with its own button. -->
          <Button
            data-person-close
            variant="ghost"
            size="icon"
            class="absolute top-2 right-2 z-10 max-md:hidden"
            :aria-label="$t('common.close')"
            @click="pane.close()"
          >
            <Cross class="size-5" aria-hidden="true" />
          </Button>
          <ProfileView :who="selected" :preview="preview" />
        </div>
      </DetailEditorPane>
    </template>
  </ListDetail>
</template>
