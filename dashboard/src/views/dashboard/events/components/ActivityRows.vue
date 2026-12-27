<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The rows of an activity feed, each with its replay button. The Home panel and the Events page both draw them.
import { computed, ref, shallowRef, type Component } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { useChannelAccess } from '@/api/access';
import { ApiError } from '@/api/errors';
import { useActivityReplay, type ActivityEvent } from '@/api/home';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import UserName from '@/components/layout/UserName.vue';
import { Button } from '@/components/ui/button';
import { Tooltip, TooltipContent, TooltipTrigger } from '@/components/ui/tooltip';
import { errorToast } from '@/composables/useActionToast';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useTime } from '@/composables/useTime';
import { claimError } from '@/lib/errors';
import { newestFirst } from '@/lib/order';

import Repeat from '~icons/nnz/repeat';

import { describeActivity, type ActivityRowText } from '../../home/components/activityKinds';

const props = defineProps<{ events: ActivityEvent[] }>();

const { t } = useI18n();
const clock = useTime();
const { channelId } = useCurrentChannel();
const access = useChannelAccess(channelId);
const replay = useActivityReplay(channelId);

// Each number gets its own singular or plural words: "1 chat message", "2 chat messages".
function counted(key: string, value: number | string | undefined): string {
  return t(`dashboard.home.activity.${key}`, { count: Number(value) });
}

const replayOpen = ref(false);
// The row the question is about; it stays set while the dialog fades out.
const replayRow = shallowRef<Row | null>(null);
const replaySubject = computed(() =>
  [replayRow.value?.title, replayRow.value?.detail].filter(Boolean).join(' · '));

function askReplay(row: Row): void {
  replayRow.value = row;
  replayOpen.value = true;
}

function confirmReplay(): void {
  replayOpen.value = false;

  if (replayRow.value !== null) {
    void replayEvent(replayRow.value.id);
  }
}

async function replayEvent(eventId: string): Promise<void> {
  try {
    const result = await replay.mutateAsync(eventId);

    const message = t('dashboard.home.activity.replayResult', {
      events: counted('replayEvents', result.eventsReplayed),
      chat: counted('replayChat', result.chatMessagesSent),
      voice: counted('replayVoice', result.ttsQueued),
      overlays: counted('replayOverlays', result.overlaysShown),
      widgets: counted('replayWidgets', result.widgetsNotified),
    });

    if (Number(result.stepsSkipped) > 0) {
      toast.warning(`${message} ${t('dashboard.home.activity.replayPartly', { steps: result.stepsSkipped })}`);

      return;
    }

    toast.success(message);
  } catch (error) {
    const status = error instanceof ApiError
      ? error.status
      : undefined;

    // 409: the event was found but nothing went out. A warning, so it never reads as a replay.
    if (status === 409) {
      claimError(error);
      toast.warning(t('dashboard.home.activity.replayNothing'));

      return;
    }

    const what = t(status === 404
      ? 'dashboard.home.activity.replayNotFound'
      : 'dashboard.home.activity.replayFailed');

    errorToast({ what, error });
  }
}

type Row = {
  id: string;
  icon: Component;
  title: string;
  // Words before and after the linked name; Vue trims a space at the edge of a tag, so each is its own field.
  lead: string | null;
  suffix: string | null;
  userId: string | null;
  platform: string;
  username: string | null;
  color: string | null;
  detail: string | undefined;
  time: string;
  canReplay: boolean;
};

function say(text: ActivityRowText): string {
  return t(text.key, text.params ?? {});
}

// The row title when the name is not a profile link: lead, name and suffix read as one sentence.
function plainTitle(
  lead: string | null,
  username: string | null,
  suffix: string | null,
): string | undefined {
  // Words around a name that is missing say nothing, so the row falls back to its detail.
  if (lead !== null && username === null)
    return undefined;

  const words = [lead, username, suffix].filter(Boolean);

  return words.length === 0
    ? undefined
    : words.join(' ');
}

const rows = computed<Row[]>(() =>
  [...props.events].sort(newestFirst((event) =>
    event.timestamp)).map((event) => {
    const view = describeActivity(event);
    const detail = say(view.detail);
    const username = event.username ?? view.actor ?? null;
    const lead = view.lead
      ? say(view.lead)
      : null;
    const suffix = view.title
      ? say(view.title)
      : null;
    const title = plainTitle(lead, username, suffix);

    return {
      id: event.id,
      icon: view.icon,
      title: title ?? detail,
      lead,
      suffix,
      userId: event.twitchUserId ?? null,
      platform: event.platform,
      username,
      color: event.color ?? null,
      detail: title === undefined
        ? undefined
        : detail,
      time: clock.weekdayTime(event.timestamp),
      // The server leaves a row out of replay when it keeps nothing to show again.
      canReplay: event.canReplay === true,
    } as const satisfies Row;
  }),
);
</script>

<template>
  <RowGroup>
    <div v-for="row in rows" :key="row.id" data-activity-row>
      <SummaryRow small-end :title="row.title" :detail="row.detail">
        <template v-if="row.userId && row.username" #title>
          <template v-if="row.lead">{{ row.lead }}{{ ' ' }}</template>
          <UserName
            :user-id="row.userId"
            :platform="row.platform"
            :name="row.username"
            :color="row.color"
          />
          <template v-if="row.suffix">{{ ' ' }}{{ row.suffix }}</template>
        </template>
        <template #leading>
          <component
            :is="row.icon"
            class="size-5 flex-none text-muted-foreground"
            aria-hidden="true"
          />
        </template>
        <template #trailing>
          <span class="text-sm text-muted-foreground tabular-nums">{{ row.time }}</span>
          <Tooltip v-if="row.canReplay && access.can('dashboard:replay')">
            <TooltipTrigger as-child>
              <Button
                data-activity-replay
                variant="ghost"
                size="icon"
                :aria-label="t('dashboard.home.activity.replay')"
                :loading="replay.isPending.value && replay.variables.value === row.id"
                :disabled="replay.isPending.value"
                @click="askReplay(row)"
              >
                <Repeat class="size-5" aria-hidden="true" />
              </Button>
            </TooltipTrigger>
            <TooltipContent>{{ t('dashboard.home.activity.replayTip') }}</TooltipContent>
          </Tooltip>
        </template>
      </SummaryRow>
    </div>
  </RowGroup>
  <ConfirmDialog
    v-model:open="replayOpen"
    tone="default"
    :title="t('dashboard.home.activity.replayAsk')"
    :description="replaySubject"
    :consequences="[
      t('dashboard.home.activity.replayAskShows'),
      t('dashboard.home.activity.replayAskSkips'),
    ]"
    :action="t('dashboard.home.activity.replay')"
    @confirm="confirmReplay"
  />
</template>
