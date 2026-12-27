<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Viewer drawer: the chatter picked in the feed, with their real totals and latest lines here.
// The foot is one row that swaps between the actions, a step and the result. Timeout and Ban act in
// this channel only. What they said in other channels has no endpoint yet, so the panel says so.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import Check from '~icons/nnz/check';
import ChevronLeft from '~icons/nnz/chevron-left';
import Clock from '~icons/nnz/clock';
import StopSign from '~icons/nnz/stop-sign';

import { useChannelAccess } from '@/api/access';
import { useCurrentUser } from '@/api/auth';
import { useBanUser, useTimeoutUser, useUnbanUser, type ChatLine } from '@/api/chat';
import { useChatRelayAccounts, useMarkRelayAccount } from '@/api/chatRelayAccounts';
import { useCommunityMember } from '@/api/community';
import { useCurrencyConfig } from '@/api/economy';
import { useViewerProfile } from '@/api/people';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import { useBackLayer } from '@/composables/useBackCloses';
import type { PanelState } from '@/composables/usePanelState';
import ProfileHeader, { type ProfilePreview } from '@/components/layout/profile/ProfileHeader.vue';
import {
  canSanction,
  channelReaches,
  roleKeys,
  type RoleKey,
} from '@/components/layout/profile/profileRoles';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import StatTile from '@/components/layout/StatTile.vue';
import { Button } from '@/components/ui/button';
import { useTime } from '@/composables/useTime';
import { emoteFrames, smallestUrl, type EmoteImages } from '@/lib/assetCards';
import { errorText } from '@/lib/errors';
import { isSamePerson, personOn, type PersonRef } from '@/lib/person';
import { useProfileDialogStore } from '@/stores/profileDialog';

type Step = 'idle' | 'pick' | 'ban' | 'done';
type Done = { text: string; undo: 'timeout' | 'ban' };

const LENGTHS = [60, 600, 3600] as const;
const LATEST = 6;

const props = defineProps<{
  chatter: PersonRef | null;
  channelId: string | null;
  // The channel's own login: its owner shows as the broadcaster.
  channelLogin?: string | null;
  // Where the channel lives: Timeout and Ban reach only a chatter of that platform.
  channelPlatform: string | null;
  lines: ChatLine[];
  hour12: boolean;
  // Picked in the People list: the way back to it, and what the list knows of someone with no record yet.
  back?: boolean;
  preview?: ProfilePreview | null;
}>();

defineEmits<{ back: [] }>();

const { t, n } = useI18n();
const clock = useTime();
const profile = useProfileDialogStore();
const timeouts = useTimeoutUser(() => props.channelId);
const banner = useBanUser(() => props.channelId);
const unbanner = useUnbanUser(() => props.channelId);

// Each read and action needs the key its endpoint checks: the member and the wallet read community:read,
// the currency name economy:config:read, Timeout and Ban act through moderation:ban, the undo through
// moderation:unban.
const access = useChannelAccess(() => props.channelId);
const canReadMember = computed<boolean>(() => access.can('community:read'));
const mayBan = computed<boolean>(() => access.can('moderation:ban'));
const canUnban = computed<boolean>(() => access.can('moderation:unban'));

const member = useCommunityMember(() => props.channelId, () =>
  canReadMember.value
    ? props.chatter
    : null);
const wallet = useViewerProfile(() => props.channelId, () =>
  member.data.value?.internalUserId ?? null);
const currency = useCurrencyConfig(() =>
  props.chatter === null || !access.can('economy:config:read')
    ? null
    : props.channelId);

const currentUser = useCurrentUser();
const me = computed<string | null>(() => currentUser.data.value?.username ?? null);

const step = ref<Step>('idle');
const done = ref<Done | null>(null);
const failure = ref('');

// The length choice and the ban question replace the actions in place, so Back cancels them like Cancel does.
useBackLayer(computed(() =>
  step.value === 'pick' || step.value === 'ban'), () => {
  go('idle');
});

const person = computed(() => member.data.value ?? null);

const theirs = computed<ChatLine[]>(() => {
  const { chatter } = props;

  return chatter
    ? props.lines.filter((line) =>
        isSamePerson(personOn(line.provider, line.userId), chatter))
    : [];
});
const latest = computed<ChatLine[]>(() =>
  theirs.value.slice(-LATEST).reverse());
const name = computed<string>(() =>
  person.value?.displayName ?? theirs.value.at(-1)?.displayName ?? props.preview?.displayName ?? '');

const state = computed<PanelState>(() => {
  if (props.chatter === null || !canReadMember.value)
    return 'empty';

  if (member.isPending.value)
    return 'loading';

  return person.value || props.preview
    ? 'ready'
    : 'error';
});

const viewerProfile = computed(() => wallet.data.value ?? null);
const roles = computed<RoleKey[]>(() =>
  person.value
    ? roleKeys(person.value, viewerProfile.value, {
        login: props.channelLogin,
        provider: props.channelPlatform,
      })
    : []);

// The bot's own lines carry its mark. An owner's account can hold both kinds of line, so every line must.
const isBot = computed<boolean>(() =>
  theirs.value.length > 0 && theirs.value.every((line) => line.botReplyKind));

// Twitch refuses Timeout and Ban on yourself, the broadcaster, and a moderator (unless you own it).
const sanctionable = computed<boolean>(() =>
  person.value !== null &&
  props.chatter !== null &&
  mayBan.value &&
  !isBot.value &&
  channelReaches(props.channelPlatform, props.chatter) &&
  canSanction(me.value, props.channelLogin, {
    username: person.value.username,
    roles: roles.value,
  }));

// A relay bot copies chat from another platform: marking it keeps its lines out of commands and counts.
const canMarkRelay = computed<boolean>(() => access.can('moderation:chat:settings:write'));
const relays = useChatRelayAccounts(() =>
  canMarkRelay.value && props.chatter !== null
    ? props.channelId
    : null);
const marker = useMarkRelayAccount(() => props.channelId);
const lastLine = computed<ChatLine | null>(() => theirs.value.at(-1) ?? null);
const isRelay = computed<boolean>(() =>
  (relays.data.value ?? []).some((relay) =>
    relay.userId === props.chatter?.id && relay.provider === props.chatter.platform));

async function markRelay(on: boolean): Promise<void> {
  if (props.chatter === null) return;

  try {
    await marker.mutateAsync({
      provider: props.chatter.platform,
      userId: props.chatter.id,
      displayName: name.value,
      isRelay: on,
    });

    failure.value = '';
  } catch (error: unknown) {
    failure.value = errorText(error, t);
  }
}

const account = computed(() => viewerProfile.value?.economy.wallet ?? null);
const currencyName = computed<string>(() =>
  currency.data.value?.currencyNamePlural ?? currency.data.value?.currencyName ?? '');
const showCurrency = computed<boolean>(() =>
  currency.data.value?.isEnabled === true && account.value !== null && currencyName.value !== '');

const lengthChoices = LENGTHS.map((seconds) => ({
  value: String(seconds),
  label: t(`dashboard.chat.lengths.${seconds}`),
}));

function timeOf(line: ChatLine): string {
  return props.hour12
    ? clock.time12(line.timestamp)
    : clock.time24(line.timestamp);
}

function emoteUrl(emote: EmoteImages): string | undefined {
  return smallestUrl(emoteFrames(emote));
}

function go(next: Step): void {
  step.value = next;
  failure.value = '';
}

function openProfile(event: MouseEvent): void {
  if (props.chatter === null) return;

  profile.open(
    props.chatter,
    event.currentTarget instanceof HTMLElement
      ? event.currentTarget
      : null,
  );
}

async function timeout(seconds: string): Promise<void> {
  if (props.chatter === null) return;

  try {
    await timeouts.mutateAsync({
      targetUserId: props.chatter.id,
      durationSeconds: Number(seconds),
    });

    done.value = {
      text: t('dashboard.chat.viewer.timedOut', {
        name: name.value,
        length: t(`dashboard.chat.lengths.${seconds}`),
      }),
      undo: 'timeout',
    };

    go('done');
  } catch (error: unknown) {
    go('idle');
    failure.value = errorText(error, t);
  }
}

async function ban(): Promise<void> {
  if (props.chatter === null) return;

  try {
    await banner.mutateAsync({ targetUserId: props.chatter.id, scope: 'this_channel' });
    done.value = { text: t('dashboard.chat.viewer.banned', { name: name.value }), undo: 'ban' };
    go('done');
  } catch (error: unknown) {
    go('idle');
    failure.value = errorText(error, t);
  }
}

async function undo(): Promise<void> {
  if (props.chatter === null) return;

  try {
    await unbanner.mutateAsync({ targetUserId: props.chatter.id, scope: 'this_channel' });
    go('idle');
  } catch (error: unknown) {
    failure.value = errorText(error, t);
  }
}
</script>

<template>
  <PanelCard
    class="h-full"
    :title="$t('dashboard.chat.viewer.title')"
    pad
    :state="state"
    :empty-text="$t('dashboard.chat.viewer.empty')"
    :error-text="$t('dashboard.chat.viewer.error')"
    :error="member.error.value"
    @retry="member.refetch()"
  >
    <template #actions>
      <Button
        v-if="back"
        data-viewer-back
        variant="ghost"
        size="sm"
        :aria-label="$t('dashboard.chat.people.back')"
        @click="$emit('back')"
      >
        <ChevronLeft class="size-4" aria-hidden="true" />
        {{ $t('dashboard.chat.people.title') }}
      </Button>
      <Button
        v-if="chatter !== null && canReadMember"
        data-viewer-profile
        variant="ghost"
        size="sm"
        @click="openProfile"
      >
        {{ $t('dashboard.chat.viewer.profile') }}
      </Button>
    </template>
    <div class="grid min-w-0 grid-cols-[minmax(0,1fr)] gap-7">
      <ProfileHeader
        flush
        :person="person"
        :platform="chatter?.platform ?? null"
        :preview="preview"
        :profile="viewerProfile"
        :roles="roles"
      />
      <StatTile
        v-if="showCurrency && account"
        plain
        :label="currencyName"
        :value="Number(account.balance)"
        :context="$t('dashboard.chat.viewer.earned', { count: n(Number(account.lifetimeEarned)) })"
      />
      <section class="grid gap-2">
        <h3 class="text-sm font-medium">{{ $t('dashboard.chat.viewer.latest') }}</h3>
        <p v-if="latest.length === 0" class="text-sm text-muted-foreground">
          {{ $t('dashboard.chat.viewer.noMessages') }}
        </p>
        <ul v-else class="grid gap-1">
          <li
            v-for="line in latest"
            :key="line.id"
            data-viewer-message
            class="flex gap-2 text-sm"
          >
            <time class="flex-none text-muted-foreground tabular-nums" :datetime="line.timestamp">{{
              timeOf(line)
            }}</time>
            <span data-viewer-text class="min-w-0 flex-1 wrap-anywhere">
              <template v-for="(fragment, at) in line.fragments" :key="at">
                <img
                  v-if="fragment.emote && emoteUrl(fragment.emote)"
                  :src="emoteUrl(fragment.emote)"
                  :alt="fragment.text"
                  class="mx-0.5 inline-block h-[1.5em] align-middle"
                />
                <template v-else>{{ fragment.text }}</template>
              </template>
            </span>
          </li>
        </ul>
      </section>
      <InlineNotice
        v-if="relays.isError.value"
        tone="error"
        :error="relays.error.value"
        compact
        @retry="relays.refetch()"
      >
        {{ $t('dashboard.chat.viewer.relayFailed') }}
      </InlineNotice>
      <RowGroup v-else-if="canMarkRelay && !isBot && lastLine?.provider && relays.data.value">
        <SettingRow
          data-viewer-relay
          :title="$t('dashboard.chat.viewer.relay')"
          :description="$t('dashboard.chat.viewer.relayHelp')"
          :model-value="isRelay"
          :disabled="marker.isPending.value"
          @update:model-value="markRelay"
        />
      </RowGroup>
      <section class="grid gap-2">
        <h3 class="text-sm font-medium">{{ $t('dashboard.chat.viewer.other') }}</h3>
        <p class="text-sm text-muted-foreground">
          {{ $t('dashboard.chat.viewer.otherUnavailable') }}
        </p>
      </section>
    </div>
    <template v-if="chatter !== null" #footer>
      <div class="flex min-h-9 items-center gap-2">
        <InlineNotice v-if="failure" tone="error" compact class="min-w-0 flex-1">
          {{ $t('dashboard.chat.viewer.failed') }} {{ failure }}
        </InlineNotice>
        <template v-else-if="step === 'done' && done">
          <span class="flex min-w-0 flex-1 items-center gap-2 text-sm" role="status">
            <Check class="size-4 flex-none" aria-hidden="true" />
            <span class="min-w-0">{{ done.text }}</span>
          </span>
        </template>
        <template v-else-if="step === 'ban'">
          <span class="min-w-0 flex-1 text-sm">{{
            $t('dashboard.chat.viewer.banAsk', { name })
          }}</span>
        </template>
        <template v-else-if="step === 'pick'">
          <div class="min-w-0 flex-1">
            <SegmentedControl
              :label="$t('dashboard.chat.viewer.length')"
              :options="lengthChoices"
              model-value=""
              @update:model-value="timeout"
            />
          </div>
        </template>
        <div v-else class="flex-1" />

        <template v-if="step === 'done' && done">
          <Button v-if="canUnban" variant="outline" size="sm" @click="undo">
            {{ done.undo === 'ban' ? $t('dashboard.chat.viewer.unban') : $t('dashboard.chat.viewer.undo') }}
          </Button>
        </template>
        <template v-else-if="step === 'ban' && access.can('moderation:ban')">
          <Button variant="outline" size="sm" @click="go('idle')">
            {{ $t('dashboard.chat.viewer.cancel') }}
          </Button>
          <Button data-viewer-ban-confirm variant="destructive" size="sm" @click="ban">
            {{ $t('dashboard.chat.viewer.ban') }}
          </Button>
        </template>
        <template v-else-if="step === 'pick' && access.can('moderation:ban')">
          <Button variant="ghost" size="sm" @click="go('idle')">
            {{ $t('dashboard.chat.viewer.cancel') }}
          </Button>
        </template>
        <template v-else-if="access.can('moderation:ban') && sanctionable">
          <Button variant="outline" size="sm" @click="go('pick')">
            <Clock class="size-4" aria-hidden="true" />
            {{ $t('dashboard.chat.viewer.timeout') }}
          </Button>
          <Button variant="destructive" size="sm" @click="go('ban')">
            <StopSign class="size-4" aria-hidden="true" />
            {{ $t('dashboard.chat.viewer.ban') }}
          </Button>
        </template>
      </div>
    </template>
  </PanelCard>
</template>
