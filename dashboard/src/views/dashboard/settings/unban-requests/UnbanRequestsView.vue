<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The pending unban requests, read live from Twitch. Twitch closes a request with the answer and takes no second
// one, so Approve and Deny both ask first and name the person.
import { computed, ref } from 'vue';

import { useResolveUnbanRequest, useUnbanRequests, type UnbanRequest } from '@/api/unbanRequests';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import OwnPermissionNotice from '@/components/layout/OwnPermissionNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { useTime } from '@/composables/useTime';
import { ownPermissionOf } from '@/lib/errors';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';

const { can } = useCan();
const { channelId } = useCurrentChannel();
const time = useTime();

const requests = useUnbanRequests(channelId);
const resolve = useResolveUnbanRequest(channelId);
const state = usePanelState(requests, (list: UnbanRequest[]) =>
  list.length === 0);
const missing = computed(() =>
  ownPermissionOf(requests.error.value));

type Answer = 'approve' | 'deny';
type Asked = {
  id: string;
  name: string;
  answer: Answer;
};

const askOpen = ref(false);
const asked = ref<Asked>({
  id: '',
  name: '',
  answer: 'approve',
});

// What the moderator typed for each request; it goes to Twitch with Approve or Deny.
const reasons = ref<Record<string, string>>({});

function detailOf(request: UnbanRequest): string {
  return `${request.text} · ${time.relative(request.createdAt)}`;
}

function ask(request: UnbanRequest, answer: Answer): void {
  asked.value = {
    id: request.id,
    name: request.userName,
    answer,
  };

  askOpen.value = true;
}

// A refused answer leaves the question open with the reason on it, and the typed reason stays in the row.
function settle(): void {
  const { id, answer } = asked.value;

  const resolution = {
    id,
    approve: answer === 'approve',
    note: reasons.value[id]?.trim(),
  };

  resolve.mutate(resolution, {
    onSuccess: () => {
      askOpen.value = false;
    },
  });
}
</script>

<template>
  <SettingsPageFrame wide :crumb="$t('dashboard.settings.unbanRequests.crumb')">
    <p class="text-sm text-muted-foreground">{{ $t("dashboard.settings.unbanRequests.explain") }}</p>
    <PanelCard
      tier="lead"
      :title="$t('dashboard.settings.unbanRequests.listTitle')"
      :state="missing ? 'ready' : state"
      empty-kind="done"
      :empty-text="$t('dashboard.settings.unbanRequests.empty')"
      :error-text="$t('dashboard.settings.unbanRequests.loadError')"
      :error="requests.error.value"
      @retry="requests.refetch()"
    >
      <OwnPermissionNotice v-if="missing" :permission="missing" />
      <RowGroup v-else>
        <SummaryRow
          v-for="request in requests.data.value"
          :key="request.id"
          stack
          :data-request="request.id"
          :title="request.userName"
          :detail="detailOf(request)"
        >
          <template v-if="can('moderation:unbanrequest:resolve')" #trailing>
            <div class="w-64 max-sm:w-full max-sm:pl-(--row-pad-x)">
              <Input
                v-model="reasons[request.id]"
                class="bg-background"
                maxlength="500"
                :data-request-reason="request.id"
                :placeholder="$t('dashboard.settings.unbanRequests.reason')"
                :aria-label="$t('dashboard.settings.unbanRequests.reasonFor', { name: request.userName })"
              />
            </div>
            <Button
              variant="outline"
              size="sm"
              :data-request-approve="request.id"
              :disabled="resolve.isPending.value"
              @click="ask(request, 'approve')"
            >
              {{ $t("dashboard.settings.unbanRequests.approve") }}
            </Button>
            <Button
              variant="ghost"
              size="sm"
              :data-request-deny="request.id"
              :disabled="resolve.isPending.value"
              @click="ask(request, 'deny')"
            >
              {{ $t("dashboard.settings.unbanRequests.deny") }}
            </Button>
          </template>
        </SummaryRow>
      </RowGroup>
    </PanelCard>
    <ConfirmDialog
      v-model:open="askOpen"
      tone="default"
      :title="$t(`dashboard.settings.unbanRequests.ask.${asked.answer}.title`, {
        name: asked.name,
      })"
      :description="$t(`dashboard.settings.unbanRequests.ask.${asked.answer}.effect`, {
        name: asked.name,
      })"
      :action="$t(`dashboard.settings.unbanRequests.ask.${asked.answer}.action`)"
      :pending="resolve.isPending.value"
      @confirm="settle"
    />
  </SettingsPageFrame>
</template>
