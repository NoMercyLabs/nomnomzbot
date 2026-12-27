<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The live chat of the open channel: the feed, the moderation on each line, and the send box.
// The hub keeps the feed cache current; this page only reads it. Ban asks once, here, and
// bans in this channel only (the all-channels ban is its own opt-in action elsewhere).
import { refDebounced, useElementSize, useEventListener, useLocalStorage } from '@vueuse/core';
import { computed, defineAsyncComponent, onMounted, ref, useTemplateRef, watch, watchEffect } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRoute, useRouter } from 'vue-router';
import Cross from '~icons/nnz/cross';

import { useChannelAccess } from '@/api/access';
import { useCurrentUser } from '@/api/auth';
import { useChatParticipants } from '@/api/chatParticipants';
import {
  chatSearchMinLength,
  useBanUser,
  useChatHistory,
  useChatSearch,
  useChatThread,
  useViewerChatHistory,
  type ChatLine as ChatLineData,
} from '@/api/chat';
import { attentionLine, useChatAttention } from '@/api/chatAttention';
import { useCommandOutcomes } from '@/api/commandOutcomes';
import { useBotStatus } from '@/api/home';
import { useStreamInfo } from '@/api/stream';
import { useViewerChannel } from '@/api/viewer';
import { merge } from '@/lib/array';
import { claimError } from '@/lib/errors';
import { isSamePerson, personKey, personOn, type PersonRef } from '@/lib/person';
import { inOrder } from '@/realtime/chat';
import { useViewerChatLive } from '@/realtime/useViewerChatLive';
import PageHeader from '@/components/layout/PageHeader.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import SearchField from '@/components/layout/SearchField.vue';
import SidePanel from '@/components/layout/SidePanel.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import VirtualList from '@/components/layout/VirtualList.vue';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { useBackLayer } from '@/composables/useBackCloses';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useDocumentTop } from '@/composables/useDocumentTop';
import { useNarrowScreen, usePhone, useScreenFrom } from '@/composables/useLayout';
import { useOnScreenKeyboard } from '@/composables/useOnScreenKeyboard';
import { usePanelState } from '@/composables/usePanelState';
import { useQueueDecision } from '@/composables/useQueueDecision';
import ShieldToggle from '@/layouts/dashboard/ShieldToggle.vue';

import { useChatDisplay } from './chatDisplay';
import { isChatMessage, isCheerMessage } from './chatEvents';
import { streamStartRow, withStreamStart } from './chatStreamStart';
import { withCommandLines } from './commandLines';
import ChatPeoplePanel from './components/ChatPeoplePanel.vue';
import { peopleInChat, peopleTotal } from './peopleList';
import { keepsLine, shownEvent, useChatEventDisplay } from './eventDisplay';
import EventLine from './components/EventLine.vue';
import StreamStartLine from './components/StreamStartLine.vue';
import { type BanRequest, buildSlashTargets, type SlashTarget } from './slashCommands';
import AttentionLine from './components/AttentionLine.vue';
import ChatDockHeader from './components/ChatDockHeader.vue';
import ChatToolbar from './components/ChatToolbar.vue';
import ChatComposer from './components/ChatComposer.vue';
import ChatDisplayPanel from './components/ChatDisplayPanel.vue';
import ChatIdentityPanel from './components/ChatIdentityPanel.vue';
import ChatLine from './components/ChatLine.vue';
import ChatShieldAlarm from './components/ChatShieldAlarm.vue';
import ChatStatusStrip from './components/ChatStatusStrip.vue';
import { useLineActions } from './lineActions';
import { useChatAlarm } from './useChatAlarm';
import RedemptionLine from './components/RedemptionLine.vue';
import ModToolsPanel from './components/ModToolsPanel.vue';
import ViewerPanel from './components/ViewerPanel.vue';

const { t } = useI18n();
const route = useRoute();
const { channelId: openChannelId, current } = useCurrentChannel();

// The viewer chat is this page for a participant: their own voice, no search, no moderation and no
// per-person history (chat-client.md 9a). Under the viewer frame the channel comes from its name in the address.
const viewerRoute = route.meta.viewerChat === true;
// Every moderation control needs the action behind it; a previewed viewer holds none, so none shows.
const access = useChannelAccess(openChannelId);
const viewerMode = computed<boolean>(
  () => viewerRoute || (access.known.value && !access.can('moderation:chat:settings:read')),
);
const channelName = computed(() =>
  String(route.params.channel ?? ''));
const namedChannel = viewerRoute && channelName.value !== ''
  ? useViewerChannel(channelName)
  : null;
const channelId = computed(() =>
  namedChannel
    ? namedChannel.data.value?.broadcasterId ?? null
    : openChannelId.value);

const alarm = useChatAlarm(() =>
  viewerRoute
    ? null
    : channelId.value);

const history = viewerRoute
  ? useViewerChatHistory(channelId)
  : useChatHistory(channelId);
const banner = useBanUser(channelId);

if (viewerRoute) {
  useViewerChatLive(channelId);
}

// The chat in its own window, for a second monitor (owner 2026-10-14: "where is the chat popout?").
const router = useRouter();
const poppedOut = computed(() => route.meta.popout === true);

// The full address an OBS Custom Browser Dock opens.
const dockUrl = computed(() =>
  viewerRoute
    ? ''
    : location.origin + router.resolve({ name: 'popout-chat' }).href);

function popOut(): void {
  window.open(router.resolve({ name: 'popout-chat' }).href, 'nnz-chat', 'popup,width=440,height=760');
}

// A phone is narrow AND touch (the `phone:` variant); a narrow desktop window keeps the desktop page.
const phone = usePhone();

// The popout, the OBS dock and a phone share one slim header, so the feed keeps the height.
const docked = computed(() => poppedOut.value || phone.value);

// The channel's live stream beside the chat, like the Twitch app (Stoney 2026-11-13: "Player should be a toggle").
// Off until asked for, remembered per browser. A phone shows it above the chat like the Twitch app; the popout and
// the OBS dock have no room for it. The player bundle loads on demand.
const StreamPlayer = defineAsyncComponent(() =>
  import('./components/StreamPlayer.vue'));
const playerOn = useLocalStorage<boolean>('nnz.chat.player', false);
const playerLogin = computed<string>(() =>
  viewerRoute
    ? channelName.value
    : current.value?.login ?? '');
const playerShown = computed(() =>
  playerOn.value && !poppedOut.value && playerLogin.value !== '');

// The player shows the stream's own title. It takes a title once, when it is built, so it waits for the stream
// info and is rebuilt when the title changes; a viewer page or a failed read falls back to "<name> live".
const streamInfo = useStreamInfo(() =>
  playerShown.value && !viewerRoute
    ? channelId.value
    : null);
const playerTitle = computed<string>(() =>
  streamInfo.data.value?.title ||
  t('dashboard.chat.player.title', { name: current.value?.displayName ?? playerLogin.value }));
const playerReady = computed<boolean>(() =>
  viewerRoute || !streamInfo.isPending.value || streamInfo.isError.value);

// The docked header keeps the search field shut until the person asks for it; the desktop page always shows it.
const dockSearchOpen = ref(false);
const searchShown = computed(() => !docked.value || dockSearchOpen.value);

// Below md the frame lets the page grow, so the chat body takes the screen height left under whatever stands above
// it and above the bottom bar. The feed scrolls inside that, so the page does not and the bar covers nothing.
const narrow = useNarrowScreen();
// frame.css takes the app's bottom bar away while this is open, so nothing sits between box and keyboard.
const keyboard = useOnScreenKeyboard();
const body = useTemplateRef<HTMLElement>('body');
const bottomBar = ref<HTMLElement | null>(null);

// The bottom of the frame holds the bar on a phone and the safe area on every screen, so both leave the chat room.
function findBottomBar(): void {
  bottomBar.value = document.querySelector<HTMLElement>('[data-slot=frame-bottom],[data-slot=viewer-nav]');
}

onMounted(findBottomBar);
watch(narrow, findBottomBar, { flush: 'post' });

const { height: bottomBarHeight } = useElementSize(bottomBar, { width: 0, height: 0 }, { box: 'border-box' });
const above = useDocumentTop(body);

// The viewer frame keeps 6rem of bottom padding for its fixed nav (pb-24), so the body claims what the nav covers.
const bodyStyle = computed(() => {
  if (poppedOut.value || (!narrow.value && !viewerRoute))
    return undefined;

  // The wide viewer frame grows with its page too. Its nav stands above the chat, and 1rem of padding is under it.
  if (!narrow.value) {
    return {
      height: `calc(100svh - ${above.value}px - 1rem)`,
      flex: 'none',
    };
  }

  const height = `calc(100svh - ${above.value}px - ${bottomBarHeight.value}px)`;
  const marginBottom = viewerRoute
    ? `calc(${bottomBarHeight.value}px - 6rem)`
    : '0px';

  return {
    height,
    flex: 'none',
    marginBottom,
  };
});

// Closing the docked search clears what was typed.
watch(dockSearchOpen, (open) => {
  if (!open) {
    search.value = '';
  }
});

const display = useChatDisplay();
const feedRoom = useTemplateRef<HTMLElement>('feedRoom');
const lineActions = useLineActions(feedRoom);
const lineMenuOpen = ref(false);
const eventDisplay = useChatEventDisplay();
const displayOpen = ref(false);
const modToolsOpen = ref(false);
const identityOpen = ref(false);
const focused = ref<PersonRef | null>(null);

// Who is in chat. The list is read only while it is open; its count stays from the last read.
const peopleOpen = ref(false);
// The focused person was picked in the list, so the Viewer panel leads back to it.
const fromPeople = ref(false);
const canSeePeople = computed<boolean>(() => !viewerMode.value && access.can('community:read'));
const participants = useChatParticipants(channelId, computed(() =>
  peopleOpen.value && canSeePeople.value));
const currentUser = useCurrentUser();
const me = computed<string | null>(() => currentUser.data.value?.username ?? null);
const banTarget = ref<BanRequest | null>(null);
const banFailed = ref(false);
const replyTo = ref<ChatLineData | null>(null);
const threadTarget = ref<ChatLineData | null>(null);
const thread = useChatThread(channelId, () => threadTarget.value?.id ?? null, viewerMode);

function startReply(line: ChatLineData): void {
  replyTo.value = line;
  threadTarget.value = line;
}

const lines = computed<ChatLineData[]>(() => history.data.value ?? []);
const present = computed(() =>
  peopleInChat(participants.data.value ?? null, lines.value, participants.dataUpdatedAt.value));
const peopleCount = computed<number | undefined>(() =>
  participants.data.value
    ? peopleTotal(participants.data.value, present.value)
    : undefined);
const linesById = computed(() =>
  new Map(lines.value.map((line) =>
    [line.id, line])));

// The bot is in every chat of its channel, also when no line of it is loaded. Only who may read it asks.
const botStatus = useBotStatus(() =>
  !viewerRoute && access.can('channelbot:read')
    ? channelId.value
    : null);

// The names "@" offers in the composer: everyone in the loaded chat, the latest speaker first, then the
// streamer and the bot, who are always here. A notice such as "chat was cleared" belongs to no one.
const chatters = computed<string[]>(() => {
  const names = [...lines.value].reverse()
    .map((line) => line.displayName)
    .filter((name) => Boolean(name?.trim()));
  const spoke = [...new Set(names)];
  const known = new Set(spoke.map((name) =>
    name.toLowerCase()));
  // The People list adds who is here without a word, once it has been read; "@" never reads it itself.
  const listed = participants.data.value?.people.map((person) =>
    person.name) ?? [];
  const silent = merge([current.value?.displayName, botStatus.data.value?.displayName], listed)
    .filter((name): name is string =>
      name !== undefined && name !== null && name !== '' && !known.has(name.toLowerCase()));

  return [...new Set(merge(spoke, silent))];
});

// The people a slash command can name: each chatter once, with their latest message for /delete.
const slashTargets = computed<SlashTarget[]>(() =>
  buildSlashTargets(lines.value));

function parentOf(line: ChatLineData): ChatLineData | null {
  return line.replyToMessageId
    ? linesById.value.get(line.replyToMessageId) ?? null
    : null;
}

const commandOutcomes = useCommandOutcomes(channelId);
const visible = computed<ChatLineData[]>(() =>
  withCommandLines(
    lines.value.filter(
      (line) =>
        !(!display.value.relayed && line.messageType === 'relayed') &&
        !(display.value.deleted === 'hide' && line.removed === 'deleted') &&
        !(viewerRoute && Boolean(line.removed)) &&
        keepsLine(line, eventDisplay.value),
    ),
    display.value,
    commandOutcomes.data.value ?? {},
  ));

const panelState = usePanelState(history, () =>
  visible.value.length === 0);
const feedLoaded = computed(() =>
  panelState.value === 'ready' || panelState.value === 'empty');
const emptyText = computed<string>(() =>
  lines.value.length > 0
    ? t('dashboard.chat.feed.emptyCommands')
    : t('dashboard.chat.feed.empty'),
);
const live = computed(() => current.value?.isLive === true);

// Search swaps the live feed for the matches from the whole stored history, newest first.
// A page can come back empty with a cursor (the server scans a bounded slice), so an empty
// result keeps going back by itself; "Search further back" asks for older matches.
const SEARCH_PAUSE_MS = 250;
const search = ref('');
const typed = refDebounced(computed(() => search.value.trim()), SEARCH_PAUSE_MS);
const searching = computed(() => typed.value.length >= chatSearchMinLength);
const found = useChatSearch(channelId, typed);
const foundLines = computed<ChatLineData[]>(() =>
  (found.data.value?.pages ?? []).flatMap((page) => page.messages));
const searchState = usePanelState(found, () =>
  foundLines.value.length === 0);
// Only a finished search says it reached the first message; a failed one says nothing of the sort.
const searchDone = computed(() =>
  searchState.value === 'ready' || searchState.value === 'empty');

watchEffect(() => {
  if (foundLines.value.length > 0 || !found.hasNextPage.value || found.isFetching.value) return;

  void found.fetchNextPage();
});

// The review-queue items that need a moderator show in the feed at their place in time (Stoney 2026-12-22:
// "i need to be able to see all items that require my attention"). A viewer never sees them.
const canSeeAttention = computed<boolean>(() =>
  !viewerMode.value && display.value.attention && access.can('moderation:queue:read'));
const canResolve = computed<boolean>(() =>
  access.can('moderation:queue:resolve'));
const attention = useChatAttention(channelId, canSeeAttention);
const decision = useQueueDecision(channelId);

const withAttention = computed<ChatLineData[]>(() => {
  const items = canSeeAttention.value
    ? attention.data.value ?? []
    : [];

  return items.reduce(
    (feed, item) =>
      inOrder(feed, attentionLine(item, channelId.value ?? '')),
    visible.value,
  );
});

// A live stream starts at a hard line; the view sits there, with the earlier chat above it. The start time is
// the stream's own, so a reload or a page opened mid-stream puts the line in the same place.
const streamOfFeed = useStreamInfo(() =>
  viewerRoute || !display.value.streamStart
    ? null
    : channelId.value);

const withStart = computed<readonly ChatLineData[]>(() =>
  withStreamStart(withAttention.value, streamOfFeed.data.value, channelId.value ?? ''));

const feedLines = computed<readonly ChatLineData[]>(() =>
  searching.value
    ? foundLines.value
    : withStart.value);

const startRow = computed<number | undefined>(() =>
  searching.value
    ? undefined
    : streamStartRow(feedLines.value));

// While an item is open, a count above the feed jumps to the oldest one, so none scrolls away unseen.
const feedList = ref<{ scrollToRow: (index: number) => void } | null>(null);
const openAttention = computed<number[]>(() =>
  feedLines.value.flatMap((line, index) =>
    line.attention?.status === 'pending'
      ? [index]
      : []));

function jumpToAttention(): void {
  const oldest = openAttention.value[0];

  if (oldest === undefined) return;

  feedList.value?.scrollToRow(oldest);
}

const sharedSession = computed<boolean>(() =>
  feedLines.value.some((line) => Boolean(line.sourceChannelName)));

const feedPanel = computed(() =>
  searching.value
    ? {
        title: t('dashboard.chat.search.title'),
        description: searchDone.value
          ? t('dashboard.chat.search.count', { count: foundLines.value.length, query: typed.value })
          : '',
        state: searchState.value,
        emptyText: t('dashboard.chat.search.empty', { query: typed.value }),
        errorText: t('dashboard.chat.search.error'),
      }
    : {
        title: t('dashboard.chat.feed.title'),
        // No number until the lines have arrived: "0 messages" would be a claim.
        description: feedLoaded.value
          ? t('dashboard.chat.feed.count', { count: visible.value.filter(isChatMessage).length })
          : '',
        state: panelState.value,
        emptyText: emptyText.value,
        errorText: t('dashboard.chat.feed.error'),
      });

function retryFeed(): void {
  if (searching.value) {
    void found.refetch();

    return;
  }

  void history.refetch();
}

const banOpen = computed(() => banTarget.value !== null);

// Focus on one chatter: their lines light up, the rest step back, the Viewer panel shows them.
// Picking the same chatter again, Escape, or closing the Viewer ends it.
function isFocused(person: PersonRef): boolean {
  return focused.value !== null && isSamePerson(person, focused.value);
}

const chatterOf = (line: ChatLineData) =>
  personOn(line.provider, line.userId);

const isFocusedLine = (line: ChatLineData): boolean =>
  isFocused(chatterOf(line));

function focusOf(line: ChatLineData): 'on' | 'dim' | undefined {
  // Someone picked in the list may not have spoken; then there is nothing to light up.
  if (!focusedSpoke.value)
    return undefined;

  return isFocusedLine(line)
    ? 'on'
    : 'dim';
}

function pickChatter(line: ChatLineData): void {
  fromPeople.value = false;

  focused.value = isFocusedLine(line)
    ? null
    : chatterOf(line);
}

function pickPerson(person: PersonRef): void {
  fromPeople.value = true;
  peopleOpen.value = false;
  focused.value = person;
}

function backToPeople(): void {
  focused.value = null;
  peopleOpen.value = true;
}

const focusedSpoke = computed<boolean>(() =>
  lines.value.some(isFocusedLine));
const focusedPerson = computed(() =>
  present.value.find((person) =>
    isFocused(personOn(person.provider, person.userId))));
const focusedPreview = computed(() =>
  focusedPerson.value
    ? {
        displayName: focusedPerson.value.name,
        username: focusedPerson.value.name,
        profileImageUrl: focusedPerson.value.pictureUrl,
      }
    : null);
const focusedName = computed<string>(() =>
  lines.value.filter(isFocusedLine).at(-1)?.displayName ?? focusedPerson.value?.name ?? '');

watch(focused, (person) => {
  if (person === null) {
    fromPeople.value = false;
  }
});

function closeViewer(): void {
  focused.value = null;
}

// A viewer has no Viewer panel, so the focus itself takes the history step; for a moderator the panel does.
useBackLayer(computed(() =>
  viewerMode.value && focused.value !== null), closeViewer);

// The viewer panel is open while a chatter is in focus; closing the drawer ends the focus.
const viewerOpen = computed<boolean>({
  get: () =>
    focused.value !== null,
  set: (open) => {
    if (!open) {
      closeViewer();
    }
  },
});

// Side panels never squeeze the chat: two fit beside it on a wide screen, else one. Opening one more closes
// the panel opened longest ago (owner 2026-10-14: "maybe only allow both if there is enough space?").
type ChatPanel = 'viewer' | 'people' | 'display' | 'modTools' | 'identity';

const twoPanelsFit = useScreenFrom('twoPanels');
const openOrder = ref<ChatPanel[]>([]);
const closers = {
  viewer: closeViewer,
  people: () => {
    peopleOpen.value = false;
  },
  display: () => {
    displayOpen.value = false;
  },
  modTools: () => {
    modToolsOpen.value = false;
  },
  identity: () => {
    identityOpen.value = false;
  },
} as const satisfies Record<ChatPanel, () => void>;

function track(panel: ChatPanel, open: boolean): void {
  openOrder.value = openOrder.value.filter((other) =>
    other !== panel);

  if (!open) return;

  openOrder.value.push(panel);
  makeRoom();
}

function makeRoom(): void {
  const room = twoPanelsFit.value
    ? 2
    : 1;

  while (openOrder.value.length > room) {
    const oldest = openOrder.value.shift() as ChatPanel;

    closers[oldest]();
  }
}

// A window made narrower with two panels open closes the older one too.
watch(twoPanelsFit, makeRoom);

watch(viewerOpen, (open) =>
  track('viewer', open));

watch(peopleOpen, (open) =>
  track('people', open));

watch(displayOpen, (open) =>
  track('display', open));

watch(modToolsOpen, (open) =>
  track('modTools', open));

watch(identityOpen, (open) =>
  track('identity', open));

function clearFocusOnEscape(event: KeyboardEvent): void {
  if (event.key === 'Escape') {
    focused.value = null;
  }
}

useEventListener(document, 'keydown', clearFocusOnEscape);

function askBan(line: ChatLineData): void {
  askBanRequest({
    userId: line.userId,
    displayName: line.displayName,
    reason: null,
  });
}

function askBanRequest(request: BanRequest): void {
  banFailed.value = false;
  banTarget.value = request;
}

function closeBan(open: boolean): void {
  if (!open) {
    banTarget.value = null;
  }
}

async function confirmBan(): Promise<void> {
  const target = banTarget.value;

  if (!target) return;

  try {
    await banner.mutateAsync({
      targetUserId: target.userId,
      scope: 'this_channel',
      reason: target.reason,
    });

    banTarget.value = null;
  } catch (error: unknown) {
    claimError(error);
    banTarget.value = null;
    banFailed.value = true;
  }
}
</script>

<template>
  <PageHeader v-if="!docked" :title="$t('dashboard.chat.title')" :crumb="$t('dashboard.chat.crumb')">
    <template #status>
      <StatusBadge
        :tone="live ? 'live' : 'off'"
        :label="live ? $t('dashboard.chat.status.live') : $t('dashboard.chat.status.offline')"
      />
    </template>
    <template v-if="!docked" #bar>
      <ChatToolbar
        v-model:search="search"
        v-model:player="playerOn"
        v-model:mod-tools="modToolsOpen"
        v-model:identity="identityOpen"
        v-model:display="displayOpen"
        v-model:people="peopleOpen"
        :show-people="canSeePeople"
        :people-count="peopleCount"
        :dock-url="viewerMode ? '' : dockUrl"
        :viewer="viewerMode"
        @pop-out="popOut"
      />
    </template>
  </PageHeader>
  <ChatDockHeader
    v-else
    v-model:search-open="dockSearchOpen"
    v-model:mod-tools-open="modToolsOpen"
    v-model:identity-open="identityOpen"
    v-model:display-open="displayOpen"
    v-model:people-open="peopleOpen"
    :show-people="canSeePeople"
    :people-count="peopleCount"
    :title="$t('dashboard.chat.title')"
    :live="live"
    :status-label="live ? $t('dashboard.chat.status.live') : $t('dashboard.chat.status.offline')"
    :count-label="feedPanel.description"
    :clear-focus-label="focused === null ? null : $t('dashboard.chat.viewer.clearFocus', { name: focusedName })"
    :show-frame-actions="!poppedOut"
    :player-open="poppedOut ? undefined : playerOn"
    :viewer="viewerMode"
    @update:player-open="playerOn = $event === true"
    @clear-focus="focused = null"
  >
    <!-- The pop-out and the OBS dock have no dashboard frame, so the shield toggle sits in their own bar. -->
    <template v-if="poppedOut && !viewerRoute" #urgent>
      <ShieldToggle />
    </template>
  </ChatDockHeader>
  <!-- Docked: the search field opens under the header, so the feed keeps the rest of the height. -->
  <div v-if="docked && searchShown" class="flex-none border-b border-border p-2">
    <SearchField v-model="search" :placeholder="$t('dashboard.chat.search.placeholder')" />
  </div>
  <div
    ref="body"
    data-page-body
    :data-keyboard-open="keyboard.open.value || undefined"
    :style="bodyStyle"
    class="flex min-h-0 flex-1 flex-col"
    :class="docked ? 'gap-0 p-0' : 'gap-3 p-6 max-md:py-0'"
  >
    <InlineNotice v-if="banFailed" tone="error" compact class="max-md:px-4 max-md:pt-3">
      {{ $t('dashboard.chat.ban.failed') }}
    </InlineNotice>
    <div class="flex min-h-0 flex-1 gap-3">
      <!-- With the stream on: the player on top and the chat under it on a narrow screen, the player taking the
           free width and the chat in a side column from lg up, like the Twitch app. -->
      <div class="flex min-h-0 min-w-0 flex-1 flex-col gap-3 lg:flex-row">
        <div v-if="playerShown" class="min-w-0 lg:flex lg:flex-1 lg:justify-center">
          <StreamPlayer
            v-if="playerReady"
            :key="`${playerLogin}:${playerTitle}`"
            :login="playerLogin"
            :title="playerTitle"
            :live="live"
            :offline-label="$t('dashboard.chat.player.offline', { name: current?.displayName ?? playerLogin })"
          />
        </div>
        <!-- The alarm frame is a border with its own room: an outline is painted over by the lines and the message box. -->
        <PanelCard
          :class="[docked ? 'min-h-0 flex-1' : ['min-h-96 flex-1', { 'lg:w-96 2xl:w-md lg:flex-none': playerShown }], {
            'border-2! border-destructive!': alarm.kind.value,
          }]"
          tier="lead"
          :headless="docked"
          :flush="docked"
          v-bind="feedPanel"
          :state="alarm.feedState(feedPanel.state)"
          @retry="retryFeed"
        >
          <template v-if="focused !== null && !docked" #actions>
            <Button data-focus-clear variant="ghost" size="sm" @click="focused = null">
              <Cross class="size-4" aria-hidden="true" />
              {{ $t('dashboard.chat.viewer.clearFocus', { name: focusedName }) }}
            </Button>
          </template>
          <!-- On a phone the emote tray may take the room under the feed, so the feed gives way below its usual least height. -->
          <div
            ref="feedRoom"
            class="flex h-full min-h-80 flex-col gap-2 phone:min-h-0"
            :class="{ 'bg-destructive/8': alarm.kind.value }"
          >
            <ChatShieldAlarm
              v-if="alarm.kind.value"
              :kind="alarm.kind.value"
              :since="alarm.since.value"
              :by="alarm.by.value"
              :can-turn-off="alarm.canTurnOff.value"
              :turning-off="alarm.turningOff.value"
              @turn-off="alarm.turnOff"
            />
            <ChatStatusStrip :channel-id="viewerRoute ? null : channelId" :display="display" />
            <!-- In its own row above the feed, so it never covers a line or its controls. -->
            <Button
              v-if="canSeeAttention && !searching && openAttention.length > 0"
              data-attention-jump
              variant="outline"
              size="sm"
              class="flex-none self-center border-warning"
              @click="jumpToAttention"
            >
              {{ $t('dashboard.chat.attention.open', { count: openAttention.length }) }}
            </Button>
            <VirtualList
              ref="feedList"
              :key="searching ? 'search' : 'feed'"
              :stick="!searching"
              :pause-on-hover="poppedOut"
              :hold="lineMenuOpen"
              :items="feedLines"
              :top-row="startRow"
              :item-key="(line: ChatLineData) => line.localKey ?? line.id"
              :estimate-size="40"
              :label="searching ? $t('dashboard.chat.search.label') : $t('dashboard.chat.feed.label')"
            >
              <template #default="{ item, index }">
                <StreamStartLine
                  v-if="item.streamStart"
                  :started-at="item.streamStart.startedAt"
                  :display="display"
                />
                <AttentionLine
                  v-else-if="item.attention"
                  :item="item.attention"
                  :display="display"
                  :can-resolve="canResolve"
                  :compact="poppedOut"
                  @allow="decision.allow"
                  @deny="decision.holdDeny"
                  @undo-deny="decision.cancelDeny"
                />
                <EventLine
                  v-else-if="!isCheerMessage(item) && shownEvent(item, eventDisplay)"
                  :line="item"
                  :event="shownEvent(item, eventDisplay)!"
                  :display="display"
                  :me="me"
                  :compact="poppedOut"
                  :viewer="viewerMode"
                />
                <RedemptionLine
                  v-else-if="item.redemption"
                  :line="item"
                  :display="display"
                  :me="me"
                  :compact="poppedOut"
                />
                <ChatLine
                  v-else
                  :line="item"
                  :channel-id="channelId"
                  :display="display"
                  :event="shownEvent(item, eventDisplay)"
                  :compact="poppedOut"
                  :index="index"
                  :me="me"
                  :channel-login="current?.login ?? null"
                  :channel-platform="current?.provider ?? null"
                  :focus="focusOf(item)"
                  :parent="parentOf(item)"
                  :viewer="viewerMode"
                  :shared="sharedSession"
                  :actions="lineActions"
                  @ban="askBan"
                  @focus="pickChatter"
                  @menu="lineMenuOpen = $event"
                  @reply="startReply"
                  @thread="threadTarget = $event"
                />
              </template>
            </VirtualList>
          </div>
          <template #footer>
            <template v-if="searching">
              <Button
                v-if="found.hasNextPage.value"
                data-search-more
                variant="outline"
                size="sm"
                :disabled="found.isFetchingNextPage.value"
                @click="found.fetchNextPage()"
              >
                {{ $t('dashboard.chat.search.more') }}
              </Button>
              <p v-else-if="searchDone" data-search-end class="text-sm text-muted-foreground">
                {{ $t('dashboard.chat.search.end') }}
              </p>
            </template>
            <ChatComposer
              v-else
              v-model:reply-to="replyTo"
              v-model:thread-target="threadTarget"
              :channel-id="channelId"
              :chatters="chatters"
              :targets="slashTargets"
              :channel-platform="current?.provider ?? null"
              @ask-ban="askBanRequest"
              :viewer="viewerMode"
              :thread-lines="thread.data.value ?? []"
              :thread-pending="thread.isPending.value"
              :thread-failed="thread.isError.value"
            />
          </template>
        </PanelCard>
      </div>
      <SidePanel
        v-if="!viewerMode"
        v-model:open="viewerOpen"
        data-viewer-panel
        :label="focusedName"
      >
        <ViewerPanel
          v-if="focused !== null"
          :key="personKey(focused)"
          :chatter="focused"
          :channel-id="channelId"
          :channel-login="current?.login ?? null"
          :channel-platform="current?.provider ?? null"
          :lines="visible"
          :hour12="display.timestamps === '12'"
          :back="fromPeople"
          :preview="focusedPreview"
          @back="backToPeople"
        />
      </SidePanel>
      <SidePanel
        v-if="canSeePeople"
        v-model:open="peopleOpen"
        data-people-panel
        :label="$t('dashboard.chat.people.title')"
      >
        <ChatPeoplePanel
          :listed="participants.data.value ?? null"
          :people="present"
          :failed="participants.isError.value"
          :channel-id="channelId"
          :name-colors="display.nameColors"
          @pick="pickPerson"
          @retry="participants.refetch()"
        />
      </SidePanel>
      <SidePanel v-model:open="displayOpen" see-through data-display-panel :label="$t('dashboard.chat.display.title')">
        <ChatDisplayPanel v-model="display" />
      </SidePanel>
      <SidePanel v-if="!viewerMode" v-model:open="modToolsOpen" data-mod-tools-panel :label="$t('dashboard.chat.modTools.title')">
        <ModToolsPanel :channel-id="channelId" :channel-name="current?.login ?? ''" />
      </SidePanel>
      <SidePanel v-if="!viewerMode" v-model:open="identityOpen" data-identity-panel :label="$t('dashboard.chat.identity.title')">
        <ChatIdentityPanel />
      </SidePanel>
    </div>
  </div>
  <ConfirmDialog
    :open="banOpen"
    :title="$t('dashboard.chat.ban.title', { name: banTarget?.displayName ?? '' })"
    :description="$t('dashboard.chat.ban.description', { name: banTarget?.displayName ?? '' })"
    :consequences="[$t('dashboard.chat.ban.consequences')]"
    :action="$t('dashboard.chat.ban.action')"
    :pending="banner.isPending.value"
    @update:open="closeBan"
    @confirm="confirmBan"
  />
</template>
