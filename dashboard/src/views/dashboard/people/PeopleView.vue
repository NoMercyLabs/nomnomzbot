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
// The person in view is the login in ?u=, so a link opens them.
// Typing asks the bot for every known user in any channel and shows name and avatar only. Enter or a
// click opens the person in the same profile view the dialog shows.
// A button looks a name up live on Twitch for someone the bot has never seen.
import { refDebounced, useEventListener, useLocalStorage } from '@vueuse/core';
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
import PageHeader from '@/components/layout/PageHeader.vue';
import PageTabs from '@/components/layout/PageTabs.vue';
import type { ProfilePreview } from '@/components/layout/profile/ProfileHeader.vue';
import ProfileView from '@/components/layout/profile/ProfileView.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import type { PanelState } from '@/composables/usePanelState';
import ListPanel from '@/components/layout/ListPanel.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import { useScreenFrom } from '@/composables/useLayout';
import VirtualList from '@/components/layout/VirtualList.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { useQueryPane } from '@/composables/useQueryPane';
import { useTabbedPage, type TabSpec } from '@/composables/useTabbedPage';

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
const sort = useLocalStorage<PeopleSort>('nnz.people.sort', 'recent');
const serverSort = computed<CommunitySort>(() =>
  sort.value === 'alphabetical'
    ? 'name'
    : 'last_seen',
);

const everyone = useCommunityList(channelId, 'all', '', serverSort);
const moderators = useCommunityList(channelId, 'moderator', '', serverSort);
const vips = useCommunityList(channelId, 'vip', '');
const subscribers = useCommunityList(channelId, 'subscriber', '');
const regulars = useCommunityList(channelId, 'regular', '', serverSort);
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

const sortOptions = computed(
  () =>
    [
      { value: 'recent', label: t('dashboard.people.sort.recent') },
      { value: 'alphabetical', label: t('dashboard.people.sort.alphabetical') },
    ] as const satisfies readonly { value: PeopleSort; label: string }[],
);

// The sort orders the tab list; the YouTube members panel and a typed search have their own order.
const tablet = useScreenFrom('tablet');
const sortShown = computed<boolean>(() => view.value !== 'youtube' && !searching.value);

// A to Z on a list the bot cannot order sorts the loaded rows by name, so it loads every page first.
const sortsHere = computed<boolean>(
  () => sort.value === 'alphabetical' && CLIENT_SORTED.some((tab) => tab === view.value),
);

// Never-seen people sort after everyone the bot has seen.
function seenAt(row: CommunityRow): number {
  return row.lastSeen
    ? new Date(row.lastSeen).getTime()
    : Number.NEGATIVE_INFINITY;
}

const recentHere = computed<boolean>(
  () => sort.value === 'recent' && CLIENT_SORTED.some((tab) => tab === view.value),
);

const visible = computed<CommunityRow[] | undefined>(() => {
  if (!tabRows.value)
    return tabRows.value;

  if (recentHere.value)
    return [...tabRows.value].sort((a, b) => seenAt(b) - seenAt(a));

  if (!sortsHere.value)
    return tabRows.value;

  return [...tabRows.value].sort((a, b) =>
    a.displayName.localeCompare(b.displayName, undefined, { sensitivity: 'base' }),
  );
});

watchEffect(() => {
  if (sortsHere.value) {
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
  (rows: CommunityRow[]) => rows.length === 0,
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

  return t('dashboard.people.count', { count: total }, total);
});

// The person in ?u= can sit in any loaded list (a moderator is also in All), so look in every loaded one.
const pane = useQueryPane('u', ['tab']);
const asked = computed<string>(() => pane.id.value ?? '');
const loadedRow = computed<CommunityRow | null>(() => {
  const login = asked.value.toLowerCase();

  if (login === '')
    return null;

  const loaded: CommunityRow[] = [everyone, moderators, vips, subscribers, regulars].flatMap(
    (query) => rowsOf(query) ?? [],
  );

  return loaded.find((row) => row.username.toLowerCase() === login) ?? null;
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
  loadedRow.value === null && seed.value?.login.toLowerCase() === asked.value.toLowerCase()
    ? seed.value
    : null,
);
// The person in view: the profile beside the list is the same ProfileView the dialog shows, and it loads them
// by id.
const selectedId = computed<string | null>(
  () => loadedRow.value?.id ?? seedInView.value?.id ?? null,
);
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
  pane.open(row.username);
}

function open(from: Seed): void {
  seed.value = from;
  pane.open(from.login);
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
      lookupMissing.value = login;
    }
  }
}

function isTyping(target: EventTarget | null): boolean {
  return (
    target instanceof HTMLElement && target.matches('input, textarea, select, [contenteditable]')
  );
}

// An open menu or list takes the first Escape itself (it closes in the same keypress), so the profile stays.
function isMenuOpen(): boolean {
  return (
    document.querySelector(
      '[role="menu"][data-state="open"], [role="listbox"][data-state="open"]',
    ) !== null
  );
}

// Escape closes the open profile, as the Back link and browser Back do. A key meant for the search box stays there.
function closeOnEscape(event: KeyboardEvent): void {
  if (
    event.key !== 'Escape' ||
    event.defaultPrevented ||
    isTyping(event.target) ||
    isMenuOpen() ||
    asked.value === ''
  ) return;

  pane.close();
}

useEventListener(document, 'keydown', closeOnEscape);
</script>

<template>
  <PageHeader :title="$t('dashboard.people.title')" :crumb="$t('dashboard.people.crumb')">
    <template #bar>
      <!-- Like Commands: the sort leads the bar over the list; where it sorts nothing it is hidden but keeps its
           room, so the tabs never move. On a phone it stays in the list's own head. -->
      <SegmentedControl
        v-if="tablet"
        :class="{ invisible: !sortShown }"
        :inert="!sortShown"
        v-model="sort"
        :label="$t('dashboard.people.sort.label')"
        :options="sortOptions"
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
        :description="count === undefined ? hint : `${count} · ${hint}`"
        :state="listState"
        :empty-text="emptyText"
        :empty-kind="emptyKind"
        :error-text="$t('dashboard.people.list.error')"
        @retry="searching ? found.refetch() : activeQuery.refetch()"
        @enter="openFirstHit"
      >
        <template #actions>
          <SegmentedControl
            v-if="sortShown && !tablet"
            v-model="sort"
            :label="$t('dashboard.people.sort.label')"
            :options="sortOptions"
          />
        </template>
        <div v-if="searching" class="grid gap-0.5">
          <SearchResultRow
            v-for="option in hits ?? []"
            :key="option.id"
            :option="option"
            :selected="option.subLabel.replace(/^@/, '').toLowerCase() === asked.toLowerCase()"
            @pick="openOption(option)"
          />
        </div>
        <VirtualList
          v-else
          class="h-full"
          :items="visible ?? []"
          :item-key="(row: CommunityRow) => row.id"
          :estimate-size="ROW_HEIGHT"
          :label="$t('dashboard.people.list.label')"
          @end="loadMore"
        >
          <template #default="{ item }">
            <PersonRow
              :person="item"
              :selected="item.username.toLowerCase() === asked.toLowerCase()"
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
        v-if="selectedId === null && detailState === 'loading'"
        class="flex-1"
        :title="$t('dashboard.people.detail.title')"
        state="loading"
      />
      <DetailEditorPane
        v-else
        :open="asked !== ''"
        :missing="selectedId === null"
        :idle-title="$t('dashboard.people.detail.title')"
        :idle-text="$t('dashboard.people.detail.pick')"
        :missing-text="$t('dashboard.people.detail.notFound', { login: asked })"
        :back-label="$t('dashboard.people.back')"
        @back="pane.close()"
      >
        <!-- On a phone the profile grows with its content and the page scrolls once; beside the list it scrolls
             inside its card. -->
        <div
          v-if="selectedId"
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
          <ProfileView :user-id="selectedId" :preview="preview" />
        </div>
      </DetailEditorPane>
    </template>
  </ListDetail>
</template>
