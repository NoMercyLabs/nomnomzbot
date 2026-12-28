<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import ListEnd from '~icons/nnz/playlist-add';
import Music from '~icons/nnz/note-eighth-pair';
import Plus from '~icons/nnz/add';
import { useSortable } from '@vueuse/integrations/useSortable';
import type { SortableEvent } from 'sortablejs';
import Grip from '~icons/nnz/hamburger';
import IconRules from '~icons/nnz/settings-fader';
import Trash2 from '~icons/nnz/trash';
import Ban from '~icons/nnz/do-not-enter';
import IconWarning from '~icons/nnz/alert-triangle';
import { computed, ref, useTemplateRef, type ComponentPublicInstance } from 'vue';
import { useI18n } from 'vue-i18n';

import { useChannelAccess } from '@/api/access';
import { useConnections } from '@/api/home';
import {
  usePauseMusic,
  useMusicConfig,
  useMusicQueue,
  useMusicVolume,
  usePreviousMusic,
  useRepeatMusic,
  useResumeMusic,
  useSaveMusicConfig,
  useSeekMusic,
  useSetRequestsOpen,
  useShuffleMusic,
  useSkipMusic,
  type MusicQueue,
  type QueueItem,
} from '@/api/music';
import { MAX_PLAYER_BUTTONS, usePlayerButtons } from '@/api/playerButtons';
import BoardCell from '@/components/layout/BoardCell.vue';
import UserName from '@/components/layout/UserName.vue';
import BoardGrid from '@/components/layout/BoardGrid.vue';
import type { BoardPanel } from '@/components/layout/board';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import StatusBadge, { type StatusTone } from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import { Button } from '@/components/ui/button';
import PanelBeside from '@/components/layout/PanelBeside.vue';
import SidePanel from '@/components/layout/SidePanel.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useBoard } from '@/composables/useBoard';
import { usePanelState } from '@/composables/usePanelState';

import { musicMinimums } from './components/boardPanels';
import HistoryPanel from './components/HistoryPanel.vue';
import MusicDevicePicker from './components/MusicDevicePicker.vue';
import MusicPlayerConnect from './components/MusicPlayerConnect.vue';
import MusicPlayerProblem from './components/MusicPlayerProblem.vue';
import NowPlayingCard from './components/NowPlayingCard.vue';
import PlayerButtonPicker from './components/PlayerButtonPicker.vue';
import PlayerButtons from './components/PlayerButtons.vue';
import ThanksPanel from './components/ThanksPanel.vue';
import RequesterBulkRemove from './components/RequesterBulkRemove.vue';
import RulesPanel from './components/RulesPanel.vue';
import { useQueueChanges } from './components/useQueueChanges';

const { t } = useI18n();
const { channelId } = useCurrentChannel();

const queueQuery = useMusicQueue(channelId);
const connections = useConnections(channelId);
const pause = usePauseMusic(channelId);
const resume = useResumeMusic(channelId);
const skip = useSkipMusic(channelId);
const previous = usePreviousMusic(channelId);
const seek = useSeekMusic(channelId);
const shuffle = useShuffleMusic(channelId);
const repeat = useRepeatMusic(channelId);
const volume = useMusicVolume(channelId);
const changes = useQueueChanges(channelId);
const setRequests = useSetRequestsOpen(channelId);
const access = useChannelAccess(channelId);
const canModerateQueue = computed(() => access.can('music:queue:moderate'));
const requestsOpen = computed(() => queueQuery.data.value?.requestsOpen);
const canWriteConfig = computed(() => access.can('music:config:write'));
// A player button runs an action, so only someone who may run one is offered a new button.
const canAddButton = computed(() => canWriteConfig.value && access.can('pipelines:write'));

// The panel header's Add button opens the player button picker (Stoney: "add a pannel header button").
const addingButton = ref(false);
const playerButtons = usePlayerButtons(() =>
  canAddButton.value
    ? channelId.value
    : null);
const buttonsFull = computed(() =>
  (playerButtons.data.value?.length ?? 0) >= MAX_PLAYER_BUTTONS);
const configQuery = useMusicConfig(channelId);
const saveConfig = useSaveMusicConfig(channelId);
const playbackOn = computed(() => configQuery.data.value?.isEnabled);

const playerBusy = computed<'pause' | 'resume' | 'skip' | undefined>(() => {
  if (pause.isPending.value)
    return 'pause';

  if (resume.isPending.value)
    return 'resume';

  return skip.isPending.value
    ? 'skip'
    : undefined;
});

function setPlayback(on: boolean): void {
  saveConfig.mutate({ isEnabled: on });
}

const nowPlaying = computed<NonNullable<typeof queueQuery.data.value>['nowPlaying']>(
  () => queueQuery.data.value?.nowPlaying ?? null,
);
const rows = computed<QueueItem[]>(() => queueQuery.data.value?.queue ?? []);
// One primary per group: only the first request waiting for the Music Player gets the filled Connect button.
const firstWaiting = computed<QueueItem['position'] | undefined>(
  () => rows.value.find((item) => item.waitsForMusicPlayer)?.position,
);

// A song dragged by its handle lands where it was dropped (Stoney: "i need to be able to drag mine to the end").
const queueList = useTemplateRef<HTMLElement>('queueList');

// The code stays with a song while its place changes. A request from before codes has only its place.
function rowKey(item: QueueItem): string {
  return item.code === ''
    ? `position-${item.position}`
    : item.code;
}

function dropped(event: SortableEvent): void {
  const { item: node, from: list } = event;
  // The queue can change during the drag, so the row itself says which song it is, not its old index.
  const key = node.querySelector<HTMLElement>('[data-queue-item]')?.dataset.queueItem;
  const fromIndex = rows.value.findIndex((item) => rowKey(item) === key);
  const from = rows.value[fromIndex];
  const to = rows.value[event.newIndex ?? -1];

  // Sortable moved the node itself. Put it back so Vue alone orders the rows from the server's answer;
  // a node left where it was dropped plus a keyed patch shows an order the bot does not play.
  node.remove();

  if (from === undefined) return;

  list.insertBefore(node, list.children[fromIndex] ?? null);

  if (to === undefined || from === to) return;

  changes.move(from, to);
}

// The queue list is drawn only once the queue has loaded, after the page mounted: watch for the element.
useSortable(queueList, rows, {
  handle: '[data-drag-handle]',
  animation: 150,
  watchElement: true,
  onUpdate: dropped,
});

const nowState = usePanelState(queueQuery, (queue: MusicQueue): boolean =>
  !queue.nowPlaying);
const queueState = usePanelState(
  queueQuery,
  (queue: MusicQueue): boolean => queue.queue.length === 0,
);

const spotify = computed<{ tone: StatusTone; key: string }>(() => {
  const status = connections.data.value?.find((item) => item.provider === 'spotify');

  if (status?.needsReauth)
    return { tone: 'bad', key: 'reauth' };

  return status?.connected
    ? { tone: 'ok', key: 'connected' }
    : { tone: 'off', key: 'off' };
});

const removing = ref<QueueItem | null>(null);
const banning = ref(false);

function askRemove(item: QueueItem): void {
  banning.value = false;
  removing.value = item;
}

function askBan(item: QueueItem): void {
  banning.value = true;
  removing.value = item;
}

const confirmKeys = computed(() =>
  banning.value
    ? ({
        title: 'banTitle',
        body: 'banBody',
        bodyNoName: 'banBodyNoName',
        action: 'banAction',
      } as const)
    : ({
        title: 'confirmTitle',
        body: 'confirmBody',
        bodyNoName: 'confirmBodyNoName',
        action: 'confirmAction',
      } as const),
);

// Names who asked for the song, so the moderator sees whose request they take away.
const removeNote = computed<string>(() => {
  const name = removing.value?.requestedBy;
  const keys = confirmKeys.value;

  return name
    ? t(`dashboard.music.queue.${keys.body}`, { name })
    : t(`dashboard.music.queue.${keys.bodyNoName}`);
});
const confirmOpen = computed<boolean>({
  get: () => removing.value !== null,
  set: (open: boolean) => {
    if (!open) {
      removing.value = null;
    }
  },
});

function confirmRemove(): void {
  if (removing.value === null) return;

  if (banning.value) {
    changes.ban(removing.value);
  } else {
    changes.remove(removing.value);
  }

  removing.value = null;
}

const rulesOpen = ref(false);

// Stoney 2026-10-18: "the breakpoints need to be better defined based on the other component's needs". Each panel
// declares the narrowest column it renders properly in, so the board counts its columns from them.
// Stoney 2026-10-19: "i asked you to make it a togglable menu to prevent this crap!" The rules are never a column:
// they slide over the page from the right, closed by default, opened by the header button, and closed by its close
// button, Escape or the browser's Back.
const board = useTemplateRef<ComponentPublicInstance>('board');
const canSeeRules = computed(() => access.can('music:config:read'));

const panels = computed<BoardPanel[]>(() => {
  const shown: BoardPanel[] = [
    {
      id: 'now',
      label: t('dashboard.music.now.title'),
      minWidth: musicMinimums.now,
    },
    {
      id: 'queue',
      label: t('dashboard.music.queue.title'),
      minWidth: musicMinimums.queue,
    },
  ];

  if (canSeeRules.value) {
    shown.push(
      {
        id: 'history',
        label: t('dashboard.music.history.title'),
        minWidth: musicMinimums.history,
      },
      {
        id: 'thanks',
        label: t('dashboard.music.thanks.title'),
        minWidth: musicMinimums.thanks,
      },
    );
  }

  return shown;
});

const layout = useBoard('music', board, () => panels.value);
const span = layout.span;
</script>

<template>
  <PageHeader :title="$t('dashboard.music.title')">
    <template #status>
      <StatusBadge :tone="spotify.tone" :label="$t(`dashboard.music.spotify.${spotify.key}`)" />
    </template>
    <template #actions>
      <Button v-if="canSeeRules" variant="outline" @click="rulesOpen = true">
        <IconRules aria-hidden="true" />
        {{ $t("dashboard.music.rules.title") }}
      </Button>
    </template>
  </PageHeader>
  <MusicPlayerProblem />
  <PanelBeside>
    <BoardGrid ref="board" :panels="panels" :board="layout" :rows="2">
      <BoardCell panel="now" :span="span" fit>
        <!-- On a phone the card is as high as its content, never stretched to the screen with a hole in it, and
             the actions take a whole row so the Playback switch ends at the card's right edge. -->
        <PanelCard
          tier="lead"
          class="max-md:flex-none"
          actions-last-on-phone
          :title="$t('dashboard.music.now.title')"
          :state="nowState"
          :empty-text="$t('dashboard.music.now.nothing')"
          :error-text="$t('dashboard.music.now.error')"
          :error="queueQuery.error.value"
          @retry="queueQuery.refetch()"
        >
          <!-- Music on/off is not a request rule: it stops all playback, so it sits with the player it switches.
             Stoney 2026-10-19: a page menu holding only this one item was an "extra useless dropdown". -->
          <template v-if="canWriteConfig" #actions>
            <Button
              v-if="canAddButton"
              data-player-button-add
              variant="outline"
              size="sm"
              :disabled-reason="buttonsFull ? $t('dashboard.music.now.buttons.full', { max: MAX_PLAYER_BUTTONS }) : undefined"
              @click="addingButton = true"
            >
              <Plus class="size-5" aria-hidden="true" />
              {{ $t('dashboard.music.now.buttons.add') }}
            </Button>
            <LabeledSwitch
              v-if="playbackOn !== undefined"
              data-music-playback
              class="max-md:min-h-9 max-md:w-full max-md:*:last:ml-auto"
              :model-value="playbackOn"
              :label="$t('dashboard.music.playback.label')"
              :help="$t('dashboard.music.playback.help')"
              :disabled="saveConfig.isPending.value"
              @update:model-value="setPlayback"
            />
          </template>
          <NowPlayingCard
            v-if="nowPlaying"
            :track="nowPlaying"
            :observed-at="queueQuery.dataUpdatedAt.value"
            :busy="playerBusy"
            @pause="pause.mutate()"
            @resume="resume.mutate()"
            @skip="skip.mutate()"
            @previous="previous.mutate()"
            @seek="seek.mutate($event)"
            @shuffle="shuffle.mutate($event)"
            @repeat="repeat.mutate($event)"
            @volume="volume.mutate($event)"
          >
            <template #buttons>
              <PlayerButtons :track="nowPlaying" />
            </template>
          </NowPlayingCard>
          <!-- Nothing playing: the card shows its empty line and the buttons stay, so Play works and they can be arranged. -->
          <template v-if="!nowPlaying" #footer>
            <PlayerButtons :track="null" />
          </template>
        </PanelCard>
        <!-- Outside the card: an empty card renders no body, and the Add button works with nothing playing. -->
        <PlayerButtonPicker
          v-if="canAddButton"
          v-model:open="addingButton"
          :buttons="playerButtons.data.value ?? []"
          :index="null"
        />
      </BoardCell>
      <BoardCell panel="queue" :span="span">
        <PanelCard
          :title="$t('dashboard.music.queue.title')"
          :description="
            rows.length > 0 ? $t('dashboard.music.queue.waiting', { count: rows.length }) : undefined
          "
          :state="queueState"
          :empty-text="$t('dashboard.music.queue.empty')"
          :error-text="$t('dashboard.music.queue.error')"
          :error="queueQuery.error.value"
          @retry="queueQuery.refetch()"
        >
          <RequesterBulkRemove :rows="rows" />
          <template #actions>
            <StatusBadge
              v-if="requestsOpen !== undefined"
              :tone="requestsOpen ? 'ok' : 'off'"
              :label="
                $t(requestsOpen ? 'dashboard.music.queue.open' : 'dashboard.music.queue.closed')
              "
              data-requests-state
            />
            <MusicDevicePicker
              v-if="access.can('music:remote:control')"
              :channel-id="channelId"
              :start-playing="queueQuery.data.value?.blockedReason === 'noSpotifyDevice'"
            />
            <Button
              v-if="canModerateQueue && requestsOpen !== undefined"
              variant="outline"
              size="sm"
              :loading="setRequests.isPending.value"
              data-toggle-requests
              @click="setRequests.mutate({ open: !requestsOpen })"
            >
              {{
                $t(
                  requestsOpen
                    ? "dashboard.music.queue.closeAction"
                    : "dashboard.music.queue.openAction",
                )
              }}
            </Button>
          </template>
          <p
            v-if="queueQuery.data.value?.blockedReason === 'noSpotifyDevice'"
            data-queue-blocked
            role="status"
            class="mb-3 flex items-center gap-2 px-(--row-pad-x) text-sm text-muted-foreground"
          >
            <IconWarning class="size-5 flex-none" aria-hidden="true" />
            {{ $t("dashboard.music.queue.noSpotifyDevice") }}
          </p>
          <div ref="queueList" data-queue-list>
            <!-- list-order: the song queue; its order is the play order, and the person drags rows to change it -->
            <SummaryRow
              v-for="item in rows"
              :key="rowKey(item)"
              :title="item.trackName"
              :detail="item.artist"
              truncate
              :data-queue-item="rowKey(item)"
            >
              <template v-if="item.requestedBy || item.waitsForMusicPlayer" #meta>
                <i18n-t v-if="item.requestedBy" keypath="dashboard.music.queue.by" scope="global">
                  <template #name>
                    <UserName
                      :user-id="item.requesterId"
                      :platform="item.requesterPlatform ?? undefined"
                      :name="item.requestedBy"
                      :color="item.requesterColor"
                    />
                  </template>
                </i18n-t>
                <span
                  v-if="item.waitsForMusicPlayer"
                  data-queue-waiting
                  class="block text-foreground"
                >
                  {{ $t("dashboard.music.queue.waitingForPlayer") }}
                </span>
              </template>
              <template #leading>
                <span
                  v-if="canModerateQueue"
                  data-drag-handle
                  :title="$t('dashboard.music.queue.drag')"
                  class="-ml-1 flex size-6 flex-none cursor-grab items-center justify-center text-muted-foreground active:cursor-grabbing"
                >
                  <Grip class="size-4" aria-hidden="true" />
                </span>
                <span
                  data-queue-number
                  class="w-8 flex-none text-sm tabular-nums text-muted-foreground"
                >
                  {{ `#${item.number}` }}
                </span>
                <img
                  v-if="item.imageUrl"
                  :src="item.imageUrl"
                  alt=""
                  class="size-14 flex-none rounded-md object-cover"
                />
                <span
                  v-else
                  class="flex size-14 flex-none items-center justify-center rounded-md bg-muted text-muted-foreground"
                >
                  <Music class="size-4" aria-hidden="true" />
                </span>
              </template>
              <template v-if="canModerateQueue || item.waitsForMusicPlayer" #trailing>
                <MusicPlayerConnect
                  v-if="item.waitsForMusicPlayer"
                  :primary="item.position === firstWaiting"
                />
                <Button
                  v-if="canModerateQueue"
                  variant="outline"
                  size="sm"
                  :aria-label="$t('dashboard.music.queue.nextRow', { title: item.trackName })"
                  @click="changes.promote(item)"
                >
                  <ListEnd aria-hidden="true" />
                  {{ $t("dashboard.music.queue.next") }}
                </Button>
                <Button
                  v-if="canModerateQueue"
                  variant="ghost"
                  size="icon-sm"
                  :aria-label="$t('dashboard.music.queue.remove', { title: item.trackName })"
                  @click="askRemove(item)"
                >
                  <Trash2 aria-hidden="true" />
                </Button>
                <Button
                  v-if="canModerateQueue"
                  variant="ghost"
                  size="icon"
                  :aria-label="$t('dashboard.music.queue.banRow', { title: item.trackName })"
                  data-ban-song
                  @click="askBan(item)"
                >
                  <Ban class="size-5" aria-hidden="true" />
                </Button>
              </template>
            </SummaryRow>
          </div>
        </PanelCard>
      </BoardCell>
      <BoardCell v-if="canSeeRules" panel="history" :span="span">
        <HistoryPanel />
      </BoardCell>
      <BoardCell v-if="canSeeRules" panel="thanks" :span="span">
        <ThanksPanel />
      </BoardCell>
    </BoardGrid>
    <!-- The panel's own header carries the close button after the master switch (SidePanel's drawer close);
         h-dvh: a phone's browser bars change the visible height, so the footer must follow it. -->
    <template #panel>
      <SidePanel
        v-if="canSeeRules"
        v-model:open="rulesOpen"
        class="data-[side=right]:h-dvh data-[side=right]:max-h-dvh"
        :label="$t('dashboard.music.rules.title')"
      >
        <RulesPanel flush />
      </SidePanel>
    </template>
  </PanelBeside>
  <ConfirmDialog
    v-model:open="confirmOpen"
    :title="$t(`dashboard.music.queue.${confirmKeys.title}`)"
    :description="removeNote"
    :action="$t(`dashboard.music.queue.${confirmKeys.action}`)"
    @confirm="confirmRemove"
  >
    <div v-if="removing" class="flex items-center gap-3 rounded-lg border border-border p-2">
      <img
        v-if="removing.imageUrl"
        :src="removing.imageUrl"
        alt=""
        class="size-12 flex-none rounded-sm object-cover"
      />
      <span
        v-else
        class="flex size-12 flex-none items-center justify-center rounded-sm bg-muted text-muted-foreground"
      >
        <Music class="size-4" aria-hidden="true" />
      </span>
      <span class="grid min-w-0">
        <span data-confirm-song class="truncate text-sm font-semibold">{{
          removing.trackName
        }}</span>
        <span class="truncate text-sm text-muted-foreground">{{ removing.artist }}</span>
      </span>
    </div>
  </ConfirmDialog>
</template>
