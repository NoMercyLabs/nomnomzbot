<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One person's full profile: header, tabs and the actions. The profile dialog and the People page both show
// this view, so a person looks the same wherever you open them. It shows only what the bot stores: a tab
// with nothing to show says so.
import { injectDialogRootContext } from 'reka-ui';
import { computed, nextTick, ref, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';
import ChevronDown from '~icons/nnz/chevron-down';

import { useChannelAccess } from '@/api/access';
import { useCurrentUser } from '@/api/auth';
import {
  useBanMember,
  useCommunityMember,
  useModeratorChange,
  useVipChange,
  type CommunityMember,
} from '@/api/community';
import {
  shoutoutOutcomeKey,
  useShoutout,
  useTimeout,
  useUnban,
  useViewerProfile,
} from '@/api/people';
import { useAddMember, useRemoveMember } from '@/api/permissions';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import KeyValueList from '@/components/layout/KeyValueList.vue';
import type { KeyValueItem } from '@/components/layout/keyValueItem';
import ProfileHeader, { type ProfilePreview } from '@/components/layout/profile/ProfileHeader.vue';
import ProfileData from '@/components/layout/profile/ProfileData.vue';
import ProfileEmotes from '@/components/layout/profile/ProfileEmotes.vue';
import ProfileChat from '@/components/layout/profile/ProfileChat.vue';
import ProfileHistory from '@/components/layout/profile/ProfileHistory.vue';
import ProfileNotes from '@/components/layout/profile/ProfileNotes.vue';
import ProfileOverview from '@/components/layout/profile/ProfileOverview.vue';
import ProfilePoints from '@/components/layout/profile/ProfilePoints.vue';
import ProfileStanding from '@/components/layout/profile/ProfileStanding.vue';
import ProfileSuspicious from '@/components/layout/profile/ProfileSuspicious.vue';
import ProfileVoice from '@/components/layout/profile/ProfileVoice.vue';
import ProfileWarn from '@/components/layout/profile/ProfileWarn.vue';
import {
  canSanction,
  channelReaches,
  roleKeys,
  type RoleKey,
  hasNoTwitchEmotes,
  trustTier,
  twitchChannelReaches,
} from '@/components/layout/profile/profileRoles';
import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { Skeleton } from '@/components/ui/skeleton';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePageView } from '@/composables/usePageView';
import { useProviderName } from '@/composables/useProviderName';
import { useScrollFade } from '@/composables/useScrollFade';
import { useUndoOffer } from '@/composables/useUndoOffer';
import { useWheelSideways } from '@/composables/useWheelSideways';
import { merge } from '@/lib/array';
import { personKey, type PersonRef } from '@/lib/person';

import { ALL_TABS, BASE_TABS, type ProfileTab, SETTINGS_TABS } from './profileTabs';
import { formatLength, shortDate, TIMEOUT_LENGTHS } from '@/lib/time';

// preview: the name, login and avatar a list row or search hit already has, shown while the person loads.
const props = defineProps<{ who: PersonRef; preview?: ProfilePreview | null }>();

// The header already shows every count, so no tab repeats them. Points and Data come from the bot's stored
// profile, so they show once it loaded.

// The dialog scrolls the tabs inside itself. On a page a phone scrolls the page once, never a box inside it.
const inDialog = injectDialogRootContext(null) !== null;

// Every panel stays mounted in one grid cell, so the view takes the tallest tab's size up front and never jumps.
// A phone page and the dialog scroll as a whole, so there a short tab drops the others' height instead of trailing
// empty space.
const PANEL_CLASS =
  'col-start-1 row-start-1 data-[state=inactive]:invisible max-md:data-[state=inactive]:hidden';
const fit = inDialog
  ? 'min-h-0'
  : 'md:min-h-0';
// Below md the dialog scrolls header and tabs as one, under a sticky tab strip, and keeps the actions pinned
// below: a short window (a phone, the chat popout) otherwise squeezed the tabs or pushed the actions out of reach.
// The desktop dialog keeps its full size.
// On the page the body scrolls as one from md up, so a short window never squeezes the panel under the actions.
const body = inDialog
  ? 'max-md:min-h-0 max-md:overflow-y-auto md:contents'
  : 'md:min-h-0 md:overflow-y-auto';
const inner = inDialog
  ? 'min-h-0'
  : '';
const strip = inDialog
  ? 'max-md:sticky max-md:top-0 max-md:z-10 max-md:bg-popover'
  : '';
const scroll = inDialog
  ? 'md:overflow-y-auto'
  : '';

const { t, n, locale } = useI18n();
const platformName = useProviderName();
const { channelId, current } = useCurrentChannel();

const tabStrip = useTemplateRef<HTMLElement>('tabStrip');
const tabFade = useScrollFade(tabStrip);

useWheelSideways(tabStrip);

const confirmBan = ref(false);
const confirmModerator = ref(false);
const warnOpen = ref(false);

const member = useCommunityMember(channelId, () => props.who);
const person = computed<CommunityMember | null>(() => member.data.value ?? null);
const viewer = useViewerProfile(channelId, () =>
  person.value?.internalUserId ?? null);
const viewerProfile = computed(() => viewer.data.value ?? null);
// The tier the bot resolved and the trust score it keeps: part of the bot standing, so they live in Settings.
const tier = computed(() => trustTier(viewerProfile.value));
const trustScore = computed(() => viewerProfile.value?.trust?.trustScore);
const roles = computed<RoleKey[]>(() =>
  person.value
    ? roleKeys(person.value, viewerProfile.value, current.value)
    : [],
);
// Twitch refuses a ban or VIP on the channel's own account, so the view does not offer them.
const isOwner = computed<boolean>(() => roles.value.includes('broadcaster'));

// Timeout, Ban and Warn show only where Twitch accepts them for this person and the signed-in one.
const currentUser = useCurrentUser();
const sanctionable = computed<boolean>(
  () =>
    person.value !== null &&
    canSanction(currentUser.data.value?.username, current.value?.login, {
      username: person.value.username,
      roles: roles.value,
    }),
);

// The mutations need the channel id when they are made; the view is mounted inside a signed-in channel.
const vipChange = useVipChange(channelId);
const ban = useBanMember(channelId);
const timeouts = useTimeout(channelId);
const unban = useUnban(channelId);
const shoutout = useShoutout(channelId);

// Each control asks for the action key the bot's own gate checks, and for a channel that reaches this person, so a
// change that cannot save is never offered.
const access = useChannelAccess(channelId);
const reached = computed(() => channelReaches(current.value?.provider, props.who));
const reachedOnTwitch = computed(() => twitchChannelReaches(current.value?.provider, props.who));
const canBan = computed(() => reached.value && access.can('moderation:ban'));
const canUnban = computed(() => reached.value && access.can('moderation:unban'));
const canVip = computed(() => reachedOnTwitch.value && access.can('moderation:vip'));
const canTwitchModerator = computed(() =>
  reachedOnTwitch.value && access.can('moderation:moderator:write'));
// Twitch cannot make this person a moderator, but the bot can: its own role opens the dashboard on any platform.
// A higher role is left alone, because Make moderator would lower it.
const teamRole = computed(() => viewerProfile.value?.identity.managementRole?.toLowerCase());
const hasHigherRole = computed(() => Boolean(teamRole.value) && teamRole.value !== 'moderator');
const canTeamModerator = computed(() =>
  !reachedOnTwitch.value &&
  viewerProfile.value !== null &&
  !hasHigherRole.value &&
  access.can('roles:manage'));
const canModerator = computed(() => canTwitchModerator.value || canTeamModerator.value);
const canShoutout = computed(() => reachedOnTwitch.value && access.can('moderation:shoutout'));
const canWarn = computed(() => reachedOnTwitch.value && access.can('moderation:warn'));
const hasActions = computed(
  () =>
    canShoutout.value ||
    canVip.value ||
    canModerator.value ||
    canWarn.value ||
    canBan.value ||
    canUnban.value,
);

// Twitch answers per person; null means Twitch could not be asked, so the view says unknown instead of guessing.
const isVip = computed<boolean | null>(() => person.value?.isVip ?? null);
const vipLabel = computed<string>(() => {
  if (isVip.value === null)
    return t('profile.vip.unknown');

  return isVip.value
    ? t('profile.vip.remove')
    : t('profile.vip.make');
});
const tabs = computed(() =>
  viewerProfile.value
    ? ALL_TABS
    : merge(BASE_TABS, SETTINGS_TABS));
// On a page the open tab is ?tab=, so a link opens it and Back returns to the last one. The dialog sits over a
// page whose query is not its own, so it keeps the tab as a model: its Open full page link carries it over.
const dialogTab = defineModel<ProfileTab>('tab', { default: 'overview' });
const pageTab = usePageView(ALL_TABS, 'tab', tabs);
const tab = inDialog
  ? dialogTab
  : pageTab;
const title = computed<string>(() => person.value?.displayName ?? t('profile.title'));

// What the bot counted of the moderation on this person, beside the bans it stored one by one.
const actions = computed<KeyValueItem[]>(() => {
  const history = viewerProfile.value?.moderationHistory;

  if (!history)
    return [];

  const last =
    history.lastActionType && history.lastActionAt
      ? `${history.lastActionType} · ${dateText(history.lastActionAt)}`
      : null;

  return [
    { label: t('profile.moderation.timeouts'), value: n(Number(history.timeoutCount)) },
    { label: t('profile.moderation.bans'), value: n(Number(history.banCount)) },
    { label: t('profile.moderation.warnings'), value: n(Number(history.warningCount)) },
    { label: t('profile.moderation.deleted'), value: n(Number(history.messagesDeletedCount)) },
    { label: t('profile.moderation.lastAction'), value: last },
    {
      label: t('profile.moderation.lastWarning'),
      value: history.lastWarningAt
        ? dateText(history.lastWarningAt)
        : null,
    },
    {
      label: t('profile.moderation.warningSeen'),
      value: history.lastWarningAcknowledgedAt
        ? dateText(history.lastWarningAcknowledgedAt)
        : null,
    },
  ];
});

// A phone shows part of the last tab; choosing it slides the whole tab into view.
watch(tab, async () => {
  await nextTick();

  tabStrip.value
    ?.querySelector('[data-state="active"]')
    ?.scrollIntoView({ block: 'nearest', inline: 'nearest' });
});

// Every person opens on Overview, also when the dialog opens again: its tab outlives the view.
watch(
  () => personKey(props.who),
  () => {
    dialogTab.value = 'overview';
    confirmBan.value = false;
    confirmModerator.value = false;
    warnOpen.value = false;
  },
  { immediate: true },
);

function dateText(value: string): string {
  return shortDate(value, locale.value);
}

const moderatorChange = useModeratorChange(channelId);
const addMember = useAddMember(channelId);
const removeMember = useRemoveMember(channelId);
const moderatorPending = computed(() =>
  moderatorChange.isPending.value || addMember.isPending.value || removeMember.isPending.value);
const isModerator = computed<boolean>(() =>
  canTeamModerator.value
    ? teamRole.value === 'moderator'
    : roles.value.includes('moderator'));
const moderatorLabel = computed<string>(() =>
  isModerator.value
    ? t('profile.moderator.remove')
    : t('profile.moderator.make'));

const removeModeratorText = computed<string>(() => {
  const words = { name: title.value, platform: platformName(props.who.platform) };

  return canTeamModerator.value
    ? t('profile.moderator.askTeam', words)
    : t('profile.moderator.ask', words);
});

async function changeTeamModerator(moderator: boolean): Promise<void> {
  const userId = person.value?.internalUserId;
  const words = { name: title.value, platform: platformName(props.who.platform) };

  if (moderator) {
    await addMember.mutateAsync({ person: props.who, role: 'Moderator' });
  } else if (userId) {
    await removeMember.mutateAsync(userId);
  }

  toast.success(t(moderator
    ? 'profile.moderator.teamMade'
    : 'profile.moderator.teamRemoved', words));

  void viewer.refetch();
}

async function changeTwitchModerator(moderator: boolean): Promise<void> {
  const name = title.value;

  await moderatorChange.mutateAsync({ person: props.who, moderator });

  toast.success(t(moderator
    ? 'profile.moderator.made'
    : 'profile.moderator.removed', { name }));
}

async function changeModerator(moderator: boolean): Promise<void> {
  const change = canTeamModerator.value
    ? changeTeamModerator
    : changeTwitchModerator;

  try {
    await change(moderator);
    confirmModerator.value = false;
  } catch {
    // The open question shows the reason; without one the default failure toast does.
  }
}

function toggleModerator(): void {
  if (isModerator.value) {
    confirmModerator.value = true;

    return;
  }

  void changeModerator(true);
}

function toggleVip(): void {
  if (isVip.value === null) return;

  vipChange.mutate({
    person: props.who,
    name: title.value,
    vip: !isVip.value,
  });
}

const undoOffer = useUndoOffer(channelId);
const timeoutOf = (who: PersonRef): string => `timeout:${personKey(who)}`;

async function endTimeout(who: PersonRef, name: string): Promise<void> {
  try {
    await unban.mutateAsync({ person: who });
    toast.success(t('profile.timeout.undone', { name }));
  } catch {
    // The default failure toast gives the reason.
  }
}

// A moderator works fast: a timeout asks nothing and offers Undo. Lifting it needs its own right.
async function timeoutFor(seconds: number): Promise<void> {
  const { who } = props;
  const name = title.value;
  const mayUndo = canUnban.value;
  const message = t('profile.timeout.done', { name, length: formatLength(seconds, locale.value) });

  try {
    await timeouts.mutateAsync({ person: who, durationSeconds: seconds });
  } catch {
    // The default failure toast gives the reason.
    return;
  }

  if (!mayUndo) {
    toast.success(message);

    return;
  }

  undoOffer.offer({
    about: timeoutOf(who),
    message,
    undo: () => void endTimeout(who, name),
  });
}

async function liftBan(): Promise<void> {
  const { who } = props;

  try {
    await unban.mutateAsync({ person: who });
    undoOffer.withdraw(timeoutOf(who));
    toast.success(t('profile.unban.done', { name: title.value }));
  } catch {
    // The default failure toast gives the reason.
  }
}

async function shoutOut(): Promise<void> {
  try {
    const path = await shoutout.mutateAsync({ targetTwitchUserId: props.who.id });
    const outcome = shoutoutOutcomeKey(path);

    toast.success(t(outcome, { name: title.value }));
  } catch {
    // The default failure toast gives the reason.
  }
}

async function banNow(): Promise<void> {
  const { who } = props;

  try {
    await ban.mutateAsync({ person: who, reason: t('profile.ban.reason') });
    // The Undo of an earlier timeout would lift this ban.
    undoOffer.withdraw(timeoutOf(who));
  } catch {
    // The default failure toast gives the server's reason once the dialog closes.
  }

  confirmBan.value = false;
}
</script>

<template>
  <div data-slot="profile-view" class="flex flex-1 flex-col" :class="fit">
    <div data-profile-body class="flex flex-1 flex-col" :class="body">
      <ProfileHeader
        :person="person"
        :platform="who.platform"
        :profile="viewerProfile"
        :roles="roles"
        :preview="preview"
      />

      <div v-if="member.isPending.value" data-profile-loading class="grid gap-2 px-6 pb-4">
        <Skeleton class="h-16 rounded-lg" />
        <Skeleton class="h-32 rounded-lg" />
      </div>
      <div
        v-else-if="!person"
        data-profile-error
        role="alert"
        class="grid justify-items-start gap-3 px-6 pb-4 text-sm"
      >
        <span class="text-destructive">{{ $t("profile.error") }}</span>
        <Button variant="outline" size="sm" @click="member.refetch()">{{
          $t("common.panel.retry")
        }}</Button>
      </div>

      <Tabs v-else v-model="tab" class="flex min-w-0 flex-1 flex-col gap-0" :class="inner">
        <!-- A phone swipes the tabs sideways like the Twitch app: the cut-off last tab shows there are more. -->
        <div
          ref="tabStrip"
          class="flex-none scroll-px-6 overflow-x-auto px-6 scrollbar-none"
          :class="[strip, tabFade]"
        >
          <TabsList>
            <TabsTrigger v-for="name in tabs" :key="name" :value="name">{{
              $t(`profile.tabs.${name}`)
            }}</TabsTrigger>
          </TabsList>
        </div>
        <!-- minmax(0,1fr): one long chat link in a panel stretched every panel in the shared cell past the edge. -->
        <div class="grid flex-1 grid-cols-[minmax(0,1fr)] px-6 py-4" :class="[inner, scroll]">
          <TabsContent value="overview" force-mount :class="PANEL_CLASS">
            <!-- A failed read is not "nothing stored": it says so and offers a retry. -->
            <InlineNotice
              v-if="viewer.isError.value"
              data-profile-read-error
              tone="error"
              compact
              :on-retry="() => void viewer.refetch()"
            >
              {{ $t("profile.error") }}
            </InlineNotice>
            <ProfileOverview
              v-else
              :platform="who.platform"
              :profile="viewerProfile"
              :pending="viewer.isPending.value"
              :owner="isOwner"
              :gifter="person?.gifted ? person.gifter : null"
            />
          </TabsContent>

          <TabsContent value="chat" force-mount :class="PANEL_CLASS">
            <ProfileChat :internal-user-id="person?.internalUserId ?? null" />
          </TabsContent>

          <TabsContent value="emotes" force-mount :class="PANEL_CLASS">
            <ProfileEmotes
              :user-id="person?.internalUserId ?? null"
              :no-twitch-emotes="hasNoTwitchEmotes(viewerProfile)"
            />
          </TabsContent>

          <!-- Flat sections like the Overview, no boxes in boxes (owner 2026-10-14: "the moderation section needs
               a better ui"). -->
          <TabsContent
            value="moderation"
            force-mount
            :class="[PANEL_CLASS, 'grid content-start gap-8']"
          >
            <ProfileNotes :who="who" :name="title" />
            <ProfileHistory :internal-user-id="person.internalUserId ?? null" />
            <section v-if="actions.length > 0" data-profile-actions class="grid gap-3">
              <h3 class="text-sm font-semibold">{{ $t("profile.moderation.counts") }}</h3>
              <KeyValueList :items="actions" />
            </section>
            <ProfileSuspicious
              v-if="!isOwner && reachedOnTwitch"
              :user-id="who.id"
              :name="title"
            />
            <section data-profile-bans class="grid gap-3">
              <h3 class="text-sm font-semibold">{{ $t("profile.moderation.title") }}</h3>
              <p v-if="person.banHistory.length === 0" class="text-sm text-muted-foreground">
                {{ $t("profile.moderation.empty") }}
              </p>
              <ul v-else class="grid gap-3 text-sm">
                <li v-for="record in person.banHistory" :key="record.id" class="grid gap-0.5">
                  <span>{{ record.reason || $t("profile.moderation.noReason") }}</span>
                  <span class="text-xs text-muted-foreground">
                    {{
                      $t("profile.moderation.by", {
                        name: record.bannedBy,
                        date: dateText(record.bannedAt),
                      })
                    }}
                  </span>
                  <span
                    v-if="record.unbannedAt"
                    data-profile-ban-lifted
                    class="text-xs text-muted-foreground"
                  >{{
                    $t("profile.moderation.lifted", { date: dateText(record.unbannedAt) })
                  }}</span>
                </li>
              </ul>
            </section>
          </TabsContent>

          <template v-if="viewerProfile">
            <TabsContent value="points" force-mount :class="PANEL_CLASS">
              <ProfilePoints :profile="viewerProfile" />
            </TabsContent>

            <TabsContent value="data" force-mount :class="PANEL_CLASS">
              <ProfileData
                :profile="viewerProfile"
                :who="who"
                :name="title"
                :commands-used="Number(person?.commandsUsed ?? 0)"
              />
            </TabsContent>
          </template>

          <TabsContent value="settings" force-mount :class="PANEL_CLASS">
            <!-- What the bot keeps about this person, one label column like the Overview (owner 2026-10-14). -->
            <dl
              data-profile-settings
              class="grid grid-cols-1 gap-x-4 gap-y-1 text-sm sm:grid-cols-[minmax(6rem,max-content)_minmax(0,1fr)] sm:items-center sm:gap-y-3"
            >
              <template v-if="!isOwner">
                <dt class="text-muted-foreground">{{ $t("profile.botStanding.title") }}</dt>
                <dd class="m-0 min-w-0">
                  <ProfileStanding :who="who" :name="title" />
                </dd>
                <template v-if="tier">
                  <dt class="text-muted-foreground">{{ $t("profile.behavior.tier") }}</dt>
                  <dd data-profile-trust="tier" class="m-0 min-w-0 font-medium">
                    {{ $t(`profile.trustTier.${tier}`) }}
                  </dd>
                </template>
                <template v-if="trustScore !== undefined">
                  <dt class="text-muted-foreground">{{ $t("profile.behavior.trust") }}</dt>
                  <dd data-profile-trust="score" class="m-0 min-w-0 font-medium">
                    {{ n(Number(trustScore), { maximumFractionDigits: 0 }) }}
                  </dd>
                </template>
              </template>
              <dt class="text-muted-foreground">{{ $t("profile.voice.title") }}</dt>
              <dd class="m-0 min-w-0">
                <ProfileVoice :who="who" :name="title" />
              </dd>
            </dl>
          </TabsContent>
        </div>
      </Tabs>
    </div>

    <!-- Every action in sight (owner 2026-10-14: "we have space to not collapse things"): every action is a
           bordered button (a ghost one read as a link), so Ban stays the one strong button in the row. -->
    <div
      v-if="person && !member.isPending.value && !isOwner && hasActions"
      class="flex flex-none flex-wrap items-center gap-2 border-t border-border px-6 py-4"
    >
      <Button
        v-if="canShoutout"
        data-profile-shoutout
        type="button"
        variant="outline"
        :loading="shoutout.isPending.value"
        @click="shoutOut"
      >
        {{ $t("profile.shoutout.button") }}
      </Button>
      <Button
        v-if="canVip"
        data-profile-vip
        type="button"
        variant="outline"
        :loading="vipChange.isPending.value"
        :disabled-reason="isVip === null ? $t('common.off.waitForData') : undefined"
        @click="toggleVip"
      >
        {{ vipLabel }}
      </Button>
      <Button
        v-if="canModerator"
        data-profile-moderator
        type="button"
        variant="outline"
        :loading="moderatorPending"
        @click="toggleModerator"
      >
        {{ moderatorLabel }}
      </Button>
      <ProfileWarn v-model:open="warnOpen" :who="who" :name="title" />

      <!-- The mod actions stay together, one look each, with Ban the one strong button (owner 2026-10-15:
             "ban timeout and warn are mod actions so why is one of them a link button?"). On a phone they wrap
             one by one with the rest: as one block they pushed Ban off the screen in Dutch. -->
      <div class="contents sm:ml-auto sm:flex sm:flex-wrap sm:items-center sm:gap-2">
        <Button
          v-if="sanctionable && !person.isBanned && canWarn"
          data-profile-warn
          type="button"
          variant="outline"
          @click="warnOpen = true"
        >
          {{ $t("profile.warn.button") }}
        </Button>
        <Button
          v-if="person.isBanned && canUnban"
          data-profile-unban
          type="button"
          :loading="unban.isPending.value"
          @click="liftBan"
        >
          {{ $t("profile.unban.button") }}
        </Button>
        <template v-if="!person.isBanned && sanctionable && canBan">
          <DropdownMenu>
            <DropdownMenuTrigger as-child>
              <Button data-profile-timeout type="button" variant="outline" class="group">
                {{ $t("profile.timeout.button") }}
                <ChevronDown
                  class="size-4 transition-transform group-data-[state=open]:rotate-180"
                  aria-hidden="true"
                />
              </Button>
            </DropdownMenuTrigger>
            <DropdownMenuContent align="end">
              <DropdownMenuLabel>{{ $t("profile.timeout.menu") }}</DropdownMenuLabel>
              <DropdownMenuItem
                v-for="seconds in TIMEOUT_LENGTHS"
                :key="seconds"
                :data-profile-timeout-length="seconds"
                @select="timeoutFor(seconds)"
              >
                {{ formatLength(seconds, locale) }}
              </DropdownMenuItem>
            </DropdownMenuContent>
          </DropdownMenu>
          <Button data-profile-ban type="button" variant="destructive" @click="confirmBan = true">
            {{ $t("profile.ban.button") }}
          </Button>
        </template>
      </div>
    </div>
  </div>

  <ConfirmDialog
    v-model:open="confirmBan"
    :title="$t('profile.ban.title', { name: title })"
    :description="$t('profile.ban.description', { name: title, platform: platformName(who.platform) })"
    :action="$t('profile.ban.action', { name: title })"
    :pending="ban.isPending.value"
    @confirm="banNow"
  />
  <ConfirmDialog
    v-model:open="confirmModerator"
    :title="$t('profile.moderator.askTitle', { name: title })"
    :description="removeModeratorText"
    :action="$t('profile.moderator.remove')"
    :pending="moderatorPending"
    @confirm="changeModerator(false)"
  />
</template>
