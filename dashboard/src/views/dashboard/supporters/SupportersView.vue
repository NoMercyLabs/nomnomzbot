<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Who supports the channel: Twitch subs and gifts, cheers, and tips from the connected providers.
// Twitch rows come from the activity feed; tips come from the supporter events list.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useHomeStats, useSupporterActivity } from '@/api/home';
import { useYouTubeMemberCount } from '@/api/youtubeMembers';
import { useSupporterEvents, type SupporterEvent } from '@/api/supporters';
import ListSort from '@/components/layout/ListSort.vue';
import PageBody from '@/components/layout/PageBody.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import StatStrip from '@/components/layout/StatStrip.vue';
import StatTile from '@/components/layout/StatTile.vue';
import ShowMoreFooter from '@/components/layout/ShowMoreFooter.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import UserName from '@/components/layout/UserName.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { useShowMore } from '@/composables/useShowMore';
import { useTime } from '@/composables/useTime';
import { centsAsNumber, tipAsMoney } from '@/lib/money';
import { sortedByText } from '@/lib/order';
import { humanize } from '@/lib/text';

import Diamond from '~icons/nnz/diamond';
import GiftCard from '~icons/nnz/gift-card';
import Repeat from '~icons/nnz/repeat';
import Star from '~icons/nnz/star';

import {
  cheerRows,
  subscriptionRows,
  topCheerers,
  topGifters,
  totalBits,
  type CheerRow,
  type Person,
  type SubscriptionRow,
} from './supporterRows';

const { t, locale } = useI18n();
const time = useTime();
const { channelId } = useCurrentChannel();
const { can } = useCan();

const stats = useHomeStats(channelId);
const activity = useSupporterActivity(channelId);
const events = useSupporterEvents(channelId);

// The sort controls below put the newest support at the top until a person picks another order.
const subscriptions = computed<SubscriptionRow[]>(() =>
  subscriptionRows(activity.data.value ?? []));
const cheers = computed<CheerRow[]>(() => cheerRows(activity.data.value ?? []));
const cheerers = computed(() => topCheerers(cheers.value));
const gifters = computed(() => topGifters(subscriptions.value));
const subscriberCount = computed<number>(() => Number(stats.data.value?.subscriberCount ?? 0));
// Null when the bot could not read the YouTube members: the tile is left out, never shown as 0.
const members = useYouTubeMemberCount(channelId);
const memberCount = computed<number | null>(() => members.data.value ?? null);
// Null when the channel has no YouTube connection or hides its count: the tile is left out, never shown as 0.
const youTubeSubscribers = computed<number | null>(() => {
  const count = stats.data.value?.youTubeSubscribers;

  if (count === undefined || count === null)
    return null;

  return Number(count);
});
const hasYouTubeTiles = computed<boolean>(
  () => memberCount.value !== null || youTubeSubscribers.value !== null,
);

type PersonSort = 'created' | 'name';
type AmountSort = 'created' | 'name' | 'amount';

// A person who gave anonymously has no name and sorts first in A to Z.
const subscriptionSort = useListSortControl<PersonSort>('supporters-subscriptions', () => [
  {
    value: 'created',
    label: t('listSort.keys.created'),
    newestFirst: true,
  },
  { value: 'name', label: t('listSort.keys.name') },
]);
const cheerSort = useListSortControl<AmountSort>('supporters-cheers', () => [
  {
    value: 'created',
    label: t('listSort.keys.created'),
    newestFirst: true,
  },
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'amount',
    label: t('listSort.keys.amount'),
    newestFirst: true,
  },
]);
const tipSort = useListSortControl<AmountSort>('supporters-tips', () => [
  {
    value: 'created',
    label: t('listSort.keys.created'),
    newestFirst: true,
  },
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'amount',
    label: t('listSort.keys.amount'),
    newestFirst: true,
  },
]);

const sortedSubscriptions = computed<SubscriptionRow[]>(() =>
  subscriptionSort.sorted(subscriptions.value, (row, key) =>
    key === 'name'
      ? (row.person.name ?? '')
      : Date.parse(row.timestamp)),
);
const sortedCheers = computed<CheerRow[]>(() =>
  cheerSort.sorted(cheers.value, (row, key) => {
    switch (key) {
      case 'name':
        return row.person.name ?? '';
      case 'amount':
        return row.bits;
      case 'created':
        return Date.parse(row.timestamp);
    }
  }),
);
const sortedEvents = computed<SupporterEvent[]>(() => {
  const rows = tipSort.sorted(events.data.value ?? [], (event, key) => {
    switch (key) {
      case 'name':
        return event.supporterDisplayName;
      case 'amount':
        return Number(event.amountMinor ?? 0);
      case 'created':
        return Date.parse(event.receivedAt);
    }
  });

  // Amounts of two currencies do not compare, so each currency stays together.
  return tipSort.key.value === 'amount'
    ? sortedByText(rows, (event) =>
        event.currency ?? '')
    : rows;
});

const shownSubscriptions = useShowMore(sortedSubscriptions);
const shownCheers = useShowMore(sortedCheers);
const shownEvents = useShowMore(sortedEvents);

const subscriptionsState = usePanelState(activity, () =>
  subscriptions.value.length === 0);
const cheersState = usePanelState(activity, () =>
  cheers.value.length === 0);
const topState = usePanelState(
  activity,
  () => cheerers.value.length === 0 && gifters.value.length === 0,
);
const eventsState = usePanelState(events, (rows: SupporterEvent[]) =>
  rows.length === 0);

function when(timestamp: string): string {
  return time.dateTime(timestamp);
}

// A Kick gift and a Super Chat are listed as a cheer. A Super Chat amount is in cents of an unkept currency.
function cheerDetail(row: CheerRow): string {
  switch (row.person.platform) {
    case 'kick':
      return t('dashboard.supporters.cheers.kicks', { count: row.bits });
    case 'youtube':
      return t('dashboard.supporters.cheers.superChat');
    default:
      return t('dashboard.supporters.cheers.bits', { count: row.bits });
  }
}

function subscriptionDetail(row: SubscriptionRow): string {
  const tier = row.tier ?? '1';

  if (row.kind === 'gift')
    return t('dashboard.supporters.subs.gifted', { count: row.giftCount ?? 1, tier });

  return row.months !== null && row.months > 1
    ? t('dashboard.supporters.subs.subscribedMonths', { tier, months: row.months })
    : t('dashboard.supporters.subs.subscribed', { tier });
}

function tipAmount(event: SupporterEvent): string | null {
  if (event.amountMinor === null || event.amountMinor === undefined)
    return null;

  return event.currency
    ? tipAsMoney(event.amountMinor, event.currency, locale.value)
    : centsAsNumber(event.amountMinor, locale.value);
}

// First what arrived and from where, then the supporter's own words on their own lines.
function tipDetail(event: SupporterEvent): string {
  const parts = [
    t(`dashboard.supporters.tips.kind.${event.kind}`, humanize(event.kind)),
    t(`dashboard.supporters.connections.sources.${event.sourceKey}`, humanize(event.sourceKey)),
    tipAmount(event),
    event.tier,
  ];
  const facts = parts.filter((part) => part !== null && part !== undefined && part !== '').join(' · ');

  return event.messageText
    ? `${facts}\n${event.messageText}`
    : facts;
}

function isNamed(person: Person): person is Person & { userId: string; name: string } {
  return person.userId !== null && person.name !== null;
}
</script>

<template>
  <PageHeader :title="t('dashboard.supporters.title')" />
  <PageBody>
    <!-- A phone shows three tiles in one row; with the YouTube members tile it shows two rows of two. -->
    <StatStrip
      v-if="can('dashboard:read')"
      class="max-sm:gap-2!"
      :class="hasYouTubeTiles ? 'max-sm:grid-cols-2!' : 'max-sm:grid-cols-3!'"
    >
      <StatTile
        class="max-sm:p-3!"
        :label="t('dashboard.supporters.stats.subscribers')"
        :value="subscriberCount"
        :context="t('dashboard.supporters.stats.subscribersContext')"
      />
      <StatTile
        v-if="youTubeSubscribers !== null"
        class="max-sm:p-3!"
        :label="t('dashboard.supporters.stats.youTubeSubscribers')"
        :value="youTubeSubscribers"
        :context="t('dashboard.supporters.stats.youTubeSubscribersContext')"
      />
      <StatTile
        v-if="memberCount !== null"
        class="max-sm:p-3!"
        :label="t('dashboard.supporters.stats.members')"
        :value="memberCount"
        :context="t('dashboard.supporters.stats.membersContext')"
      />
      <StatTile
        class="max-sm:p-3!"
        :label="t('dashboard.supporters.stats.gifts')"
        :value="subscriptions.filter((row) => row.kind === 'gift').length"
        :context="t('dashboard.supporters.stats.recent')"
      />
      <StatTile
        class="max-sm:p-3!"
        :label="t('dashboard.supporters.stats.bits')"
        :value="totalBits(cheers)"
        :context="t('dashboard.supporters.stats.recent')"
      />
    </StatStrip>
    <div class="grid gap-4 lg:grid-cols-2">
      <PanelCard
        v-if="can('dashboard:read')"
        tier="lead"
        :title="t('dashboard.supporters.subs.title')"
        :state="subscriptionsState"
        :empty-text="t('dashboard.supporters.subs.empty')"
        :error-text="t('dashboard.supporters.subs.error')"
        :error="activity.error.value"
        @retry="activity.refetch()"
      >
        <template #actions>
          <ListSort
            v-bind="subscriptionSort.control.value"
            :row-count="sortedSubscriptions.length"
          />
        </template>
        <RowGroup>
          <SummaryRow
            v-for="row in shownSubscriptions.visible.value"
            :key="row.id"
            :title="row.person.name ?? ''"
            :detail="subscriptionDetail(row)"
            :meta="when(row.timestamp)"
          >
            <template #leading>
              <GiftCard
                v-if="row.kind === 'gift' || row.receivedAsGift"
                class="size-5 shrink-0 text-muted-foreground"
                role="img"
                :aria-label="t('dashboard.supporters.subs.giftMark')"
              />
              <Repeat
                v-else-if="row.kind === 'resubscribe'"
                class="size-5 shrink-0 text-muted-foreground"
                role="img"
                :aria-label="t('dashboard.supporters.subs.resubscribeMark')"
              />
              <Star
                v-else
                class="size-5 shrink-0 text-muted-foreground"
                role="img"
                :aria-label="t('dashboard.supporters.subs.subscribeMark')"
              />
            </template>
            <template #title>
              <UserName
                v-if="isNamed(row.person)"
                :user-id="row.person.userId"
                :platform="row.person.platform"
                :name="row.person.name"
                :color="row.person.color"
              />
              <span v-else>{{ t("dashboard.supporters.anonymous") }}</span>
              <span v-if="row.receivedAsGift" class="ms-1 text-muted-foreground">
                {{ t("dashboard.supporters.subs.receivedGiftDetail") }}
              </span>
              <span v-if="row.gifter !== null" class="ms-1 text-muted-foreground">
                {{ t("dashboard.supporters.subs.giftedBy") }}
                <UserName
                  v-if="isNamed(row.gifter)"
                  :user-id="row.gifter.userId"
                  :platform="row.gifter.platform"
                  :name="row.gifter.name"
                  :color="row.gifter.color"
                />
                <template v-else>{{ t("dashboard.supporters.anonymous") }}</template>
              </span>
            </template>
          </SummaryRow>
        </RowGroup>
        <template v-if="shownSubscriptions.hasMore.value" #footer>
          <ShowMoreFooter
            :remaining="shownSubscriptions.remaining.value"
            @more="shownSubscriptions.more()"
          />
        </template>
      </PanelCard>
      <PanelCard
        v-if="can('dashboard:read')"
        :title="t('dashboard.supporters.cheers.title')"
        :state="cheersState"
        :empty-text="t('dashboard.supporters.cheers.empty')"
        :error-text="t('dashboard.supporters.cheers.error')"
        :error="activity.error.value"
        @retry="activity.refetch()"
      >
        <template #actions>
          <ListSort v-bind="cheerSort.control.value" :row-count="sortedCheers.length" />
        </template>
        <RowGroup>
          <SummaryRow
            v-for="row in shownCheers.visible.value"
            :key="row.id"
            :title="row.person.name ?? ''"
            :detail="cheerDetail(row)"
            :meta="when(row.timestamp)"
          >
            <template #leading>
              <Diamond
                class="size-5 shrink-0 text-muted-foreground"
                role="img"
                :aria-label="t('dashboard.supporters.cheers.cheerMark')"
              />
            </template>
            <template #title>
              <UserName
                v-if="isNamed(row.person)"
                :user-id="row.person.userId"
                :platform="row.person.platform"
                :name="row.person.name"
                :color="row.person.color"
              />
              <span v-else>{{ t("dashboard.supporters.anonymous") }}</span>
            </template>
          </SummaryRow>
        </RowGroup>
        <template v-if="shownCheers.hasMore.value" #footer>
          <ShowMoreFooter :remaining="shownCheers.remaining.value" @more="shownCheers.more()" />
        </template>
      </PanelCard>
      <PanelCard
        v-if="can('dashboard:read')"
        :title="t('dashboard.supporters.top.title')"
        :description="t('dashboard.supporters.top.note')"
        :state="topState"
        :empty-text="t('dashboard.supporters.top.empty')"
        :error-text="t('dashboard.supporters.top.error')"
        :error="activity.error.value"
        @retry="activity.refetch()"
      >
        <h3 class="mb-2 px-(--row-pad-x) text-sm font-medium text-muted-foreground">
          {{ t("dashboard.supporters.top.cheerers") }}
        </h3>
        <RowGroup v-if="cheerers.length > 0">
          <!-- list-order: a ranking, the most bits first (topCheerers) -->
          <SummaryRow
            v-for="entry in cheerers"
            :key="`bits-${entry.key}`"
            :title="entry.person.name ?? ''"
            :detail="t('dashboard.supporters.cheers.bits', { count: entry.total })"
          >
            <template #title>
              <UserName
                v-if="isNamed(entry.person)"
                :user-id="entry.person.userId"
                :platform="entry.person.platform"
                :name="entry.person.name"
                :color="entry.person.color"
              />
            </template>
          </SummaryRow>
        </RowGroup>
        <h3 class="mt-4 mb-2 px-(--row-pad-x) text-sm font-medium text-muted-foreground">
          {{ t("dashboard.supporters.top.gifters") }}
        </h3>
        <RowGroup v-if="gifters.length > 0">
          <!-- list-order: a ranking, the most gifted subs first (topGifters) -->
          <SummaryRow
            v-for="entry in gifters"
            :key="`gift-${entry.key}`"
            :title="entry.person.name ?? ''"
            :detail="t('dashboard.supporters.top.subs', { count: entry.total })"
          >
            <template #title>
              <UserName
                v-if="isNamed(entry.person)"
                :user-id="entry.person.userId"
                :platform="entry.person.platform"
                :name="entry.person.name"
                :color="entry.person.color"
              />
            </template>
          </SummaryRow>
        </RowGroup>
      </PanelCard>
      <PanelCard
        v-if="can('supporters:read')"
        :title="t('dashboard.supporters.tips.title')"
        :state="eventsState"
        :empty-text="t('dashboard.supporters.tips.empty')"
        :error-text="t('dashboard.supporters.tips.error')"
        :error="events.error.value"
        @retry="events.refetch()"
      >
        <template #actions>
          <ListSort v-bind="tipSort.control.value" :row-count="sortedEvents.length" />
        </template>
        <RowGroup>
          <SummaryRow
            v-for="event in shownEvents.visible.value"
            :key="event.id"
            :title="event.supporterDisplayName"
            :detail="tipDetail(event)"
            :meta="when(event.receivedAt)"
          />
        </RowGroup>
        <template v-if="shownEvents.hasMore.value" #footer>
          <ShowMoreFooter :remaining="shownEvents.remaining.value" @more="shownEvents.more()" />
        </template>
      </PanelCard>
    </div>
  </PageBody>
</template>
