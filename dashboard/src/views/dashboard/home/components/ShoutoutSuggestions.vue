<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Chatters of this stream worth a shoutout (owner 2026-10-12). Shoutout sends it and marks the
// row sent; Not now drops the chatter for this stream. No one to suggest: no group at all.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { shoutoutOutcomeKey, useShoutout } from '@/api/people';
import {
  useDismissShoutoutSuggestion,
  useShoutoutSuggestions,
  type ShoutoutSuggestion,
} from '@/api/shoutouts';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import UserName from '@/components/layout/UserName.vue';
import { Avatar, AvatarFallback, AvatarImage } from '@/components/ui/avatar';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';
import { compareText, highestFirst } from '@/lib/order';

const props = defineProps<{ channelId: string | null }>();

const { t } = useI18n();

const suggestionsQuery = useShoutoutSuggestions(() => props.channelId);
const shoutout = useShoutout(() => props.channelId);
const dismiss = useDismissShoutoutSuggestion(() => props.channelId);

// Chatter id to the message key of what the bot did with the shoutout.
const sent = ref<Map<string, string>>(new Map());
// Chatter id to why the shoutout was refused.
const refused = ref<Map<string, string>>(new Map());

// Ranked by how often they streamed lately; equal counts fall back to the name A to Z.
const suggestions = computed<ShoutoutSuggestion[]>(() =>
  [...(suggestionsQuery.data.value ?? [])].sort(
    (left, right) =>
      highestFirst<ShoutoutSuggestion>((entry) => Number(entry.streamsLast30Days))(left, right) ||
      compareText(left.displayName, right.displayName),
  ),
);
const state = usePanelState(suggestionsQuery, (entries) =>
  entries.length === 0);
const waiting = computed(
  () => suggestions.value.filter((entry) => !sent.value.has(entry.twitchUserId)).length,
);

function detailOf(entry: ShoutoutSuggestion): string {
  const outcome = sent.value.get(entry.twitchUserId);

  if (outcome !== undefined)
    return t(outcome, { name: entry.displayName });

  const reason = refused.value.get(entry.twitchUserId);

  if (reason !== undefined)
    return `${t('dashboard.home.shoutouts.failed')} ${reason}`;

  const streams = t('dashboard.home.shoutouts.streams', { count: Number(entry.streamsLast30Days) });

  return !entry.lastCategory
    ? streams
    : `${streams} · ${entry.lastCategory}`;
}

async function send(entry: ShoutoutSuggestion): Promise<void> {
  refused.value.delete(entry.twitchUserId);

  try {
    const path = await shoutout.mutateAsync({ targetTwitchUserId: entry.twitchUserId });

    sent.value.set(entry.twitchUserId, shoutoutOutcomeKey(path));
  } catch (error: unknown) {
    refused.value.set(entry.twitchUserId, errorText(error, t));
  }
}
</script>

<template>
  <Skeleton v-if="state === 'loading'" class="h-11 rounded-lg" />
  <InlineNotice
    v-else-if="state === 'error'"
    data-shoutout-suggestions-error
    tone="error"
    :error="suggestionsQuery.error.value"
    compact
    class="border-t border-border px-(--row-pad-x) py-2"
    @retry="suggestionsQuery.refetch()"
  >
    {{ t("dashboard.home.shoutouts.error") }}
  </InlineNotice>
  <section v-else-if="state === 'ready'" data-shoutout-suggestions class="border-t border-border">
    <h3 data-suggestions-header class="px-(--row-pad-x) pt-1 text-xs font-medium text-muted-foreground">
      {{ t("dashboard.home.shoutouts.title", { count: waiting }) }}
    </h3>
    <RowGroup>
      <div
        v-for="entry in suggestions"
        :key="entry.twitchUserId"
        :data-suggestion="entry.twitchUserId"
      >
        <SummaryRow :title="entry.displayName" :detail="detailOf(entry)">
          <template #leading>
            <Avatar class="size-8">
              <AvatarImage
                v-if="entry.profileImageUrl"
                :src="entry.profileImageUrl"
                :alt="entry.displayName"
              />
              <AvatarFallback
                data-chat-color
                class="font-medium"
                :class="entry.color ? 'text-black' : ''"
                :style="entry.color ? { backgroundColor: entry.color } : undefined"
              >
                {{ entry.displayName.slice(0, 2).toUpperCase() }}
              </AvatarFallback>
            </Avatar>
          </template>
          <template #title>
            <UserName
              :user-id="entry.twitchUserId"
              :name="entry.displayName"
              :color="entry.color"
            />
          </template>
          <template v-if="!sent.has(entry.twitchUserId)" #trailing>
            <Button
              variant="outline"
              size="sm"
              :loading="
                shoutout.isPending.value &&
                  shoutout.variables.value?.targetTwitchUserId === entry.twitchUserId
              "
              :disabled="shoutout.isPending.value"
              @click="send(entry)"
            >
              {{ t("dashboard.home.shoutouts.send") }}
            </Button>
            <Button
              variant="ghost"
              size="sm"
              :loading="dismiss.isPending.value && dismiss.variables.value === entry.twitchUserId"
              :disabled="dismiss.isPending.value"
              @click="dismiss.mutate(entry.twitchUserId)"
            >
              {{ t("dashboard.home.shoutouts.later") }}
            </Button>
          </template>
        </SummaryRow>
      </div>
    </RowGroup>
  </section>
</template>
