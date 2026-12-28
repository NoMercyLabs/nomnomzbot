<!--
  -----------------------------------------------------------------------------
   Copyright (c) NoMercy Labs.

   This file is part of NomNomzBot. You may use, change and share it for free,
   for any noncommercial purpose, under the PolyForm Noncommercial License
   1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
   See LICENSE for details, and TRADEMARKS.md for the name and logo.

   SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
  -----------------------------------------------------------------------------
-->
<script setup lang="ts">
// The shared platform bot: its real connection state, and the reconnect that replaces it. The operator gives a
// reason, sees how many channels speak through the bot, confirms that count, then approves the new account
// with the device code. The state follows the admin hub.
import { useIntervalFn } from '@vueuse/core';
import { computed, ref } from 'vue';

import {
  usePreviewPlatformBotReconnect,
  usePollPlatformBotReconnect,
  useAdminPlatformBot,
  useStartPlatformBotReconnect,
} from '@/api/adminPlatformBot';
import { ApiError } from '@/api/errors';
import { isBotLoginWaiting } from '@/api/whiteLabelBot';
import ConnectionRow from '@/components/layout/ConnectionRow.vue';
import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PageBody from '@/components/layout/PageBody.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Field, FieldLabel } from '@/components/ui/field';
import { useBackLayer } from '@/composables/useBackCloses';
import { usePanelState } from '@/composables/usePanelState';
import { usePlatformCan } from '@/composables/usePlatformCan';

const slowDownMs = 5000;

const { can } = usePlatformCan();

const status = useAdminPlatformBot();
const preview = usePreviewPlatformBotReconnect();
const start = useStartPlatformBotReconnect();
const poll = usePollPlatformBotReconnect();

const justification = ref('');
const previewed = ref<number | null>(null);
const outcome = ref<string | null>(null);
const intervalMs = ref(5000);

const statusState = usePanelState(status, (row) =>
  row === null);
const code = computed(() => start.data.value ?? null);
const reason = computed(() => justification.value.trim());
const connection = computed(() => status.data.value?.state ?? 'NeverConnected');
const failureKey = computed(() =>
  isStale(start.error.value ?? poll.error.value)
    ? 'dashboard.admin.platformBot.stale'
    : 'dashboard.admin.platformBot.failed');
const failed = computed(
  () =>
    preview.isError.value ||
    start.isError.value ||
    poll.isError.value ||
    outcome.value !== null,
);

// The counted preview waits for a yes, so it takes a history step until the reconnect starts; Back dismisses it.
useBackLayer(computed(() =>
  previewed.value !== null && !code.value), () => {
  previewed.value = null;
});

const timer = useIntervalFn(checkApproval, intervalMs, { immediate: false });

// The channel count moved after the preview, so the server refused the confirmed number.
function isStale(error: Error | null): boolean {
  return error instanceof ApiError && error.serverCode === 'PREVIEW_STALE';
}

async function showPreview(): Promise<void> {
  outcome.value = null;
  start.reset();
  poll.reset();
  previewed.value = await preview.mutateAsync(reason.value).catch(() => null);
}

async function begin(): Promise<void> {
  if (previewed.value === null) return;

  outcome.value = null;
  timer.pause();

  const started = await start
    .mutateAsync({ justification: reason.value, confirmedAffectedChannelCount: previewed.value })
    .catch(() => null);

  if (started === null) {
    // A stale count can never be confirmed: offer the preview again.
    if (isStale(start.error.value)) {
      previewed.value = null;
    }

    return;
  }

  intervalMs.value = Number(started.interval) * 1000;
  timer.resume();
}

async function checkApproval(): Promise<void> {
  const deviceCode = code.value?.deviceCode;

  if (deviceCode === undefined || previewed.value === null || poll.isPending.value) return;

  const result = await poll
    .mutateAsync({
      deviceCode,
      justification: reason.value,
      confirmedAffectedChannelCount: previewed.value,
    })
    .catch(() => null);
  const answer = result?.status ?? 'error';

  if (answer === 'slow_down') {
    intervalMs.value += slowDownMs;
  }

  if (isBotLoginWaiting(answer)) return;

  timer.pause();
  start.reset();
  previewed.value = null;

  if (answer !== 'authorized') {
    outcome.value = answer;
  }
}
</script>

<template>
  <PageHeader :title="$t('dashboard.admin.platformBot.title')" :crumb="$t('dashboard.admin.crumb')" />
  <PageBody data-page-body>
    <PanelCard
      tier="lead"
      :title="$t('dashboard.admin.platformBot.state.title')"
      :description="$t('dashboard.admin.platformBot.state.description')"
      :state="statusState"
      :error="status.error.value"
      :empty-text="$t('dashboard.admin.platformBot.state.empty')"
      :error-text="$t('dashboard.admin.platformBot.error')"
      @retry="status.refetch()"
    >
      <!-- Operator-only: the platform bot is the admin's to fix, so a broken state is disconnected, never the streamer's attention tone. -->
      <ConnectionRow
        data-bot-state
        provider="twitch"
        :name="status.data.value?.botUsername ?? $t('dashboard.admin.platformBot.state.title')"
        :state="connection === 'ConnectedAndWorking' ? 'connected' : 'disconnected'"
        :label="$t(`dashboard.admin.platformBot.state.${connection}`)"
      />
    </PanelCard>

    <PanelCard
      v-if="can('platform:bot:manage')"
      pad
      :title="$t('dashboard.admin.platformBot.reconnect.title')"
      :description="$t('dashboard.admin.platformBot.reconnect.description')"
    >
      <div class="grid max-w-xl gap-3">
        <Field>
          <FieldLabel for="platform-bot-reason">
            {{ $t('dashboard.admin.platformBot.reconnect.reason') }}
          </FieldLabel>
          <Input id="platform-bot-reason" v-model="justification" data-field-reason />
        </Field>
        <p v-if="previewed !== null" class="text-sm" data-preview>
          {{ $t('dashboard.admin.platformBot.reconnect.preview', { count: previewed }) }}
        </p>
        <template v-if="code">
          <p class="text-sm">
            {{ $t('dashboard.admin.platformBot.reconnect.instruction') }}
          </p>
          <p
            class="rounded-md border border-border bg-muted py-3 text-center font-mono text-2xl font-semibold tracking-widest select-all"
            data-user-code
          >
            {{ code.userCode }}
          </p>
          <div class="flex flex-wrap items-center gap-2">
            <Button as="a" :href="code.verificationUri" target="_blank" rel="noopener">
              {{ $t('dashboard.admin.platformBot.reconnect.open') }}
            </Button>
            <CopyLinkButton :url="code.verificationUri" :label="$t('common.copyLink')" />
          </div>
          <p class="text-sm text-muted-foreground" role="status">
            {{ $t('dashboard.admin.platformBot.reconnect.waiting') }}
          </p>
        </template>
        <InlineNotice v-if="failed" tone="error" compact data-failure>
          {{ $t(outcome !== null ? 'dashboard.admin.platformBot.denied' : failureKey) }}
        </InlineNotice>
      </div>
      <template #footer>
        <div class="flex w-full justify-end gap-2">
          <Button
            v-if="previewed === null"
            data-action-preview
            :loading="preview.isPending.value"
            :disabled-reason="reason === '' ? $t('common.off.fillIn') : undefined"
            @click="showPreview"
          >
            {{ $t('dashboard.admin.platformBot.reconnect.previewAction') }}
          </Button>
          <Button
            v-else-if="!code"
            data-action-start
            :loading="start.isPending.value"
            @click="begin"
          >
            {{ $t('dashboard.admin.platformBot.reconnect.start', { count: previewed }) }}
          </Button>
        </div>
      </template>
    </PanelCard>
  </PageBody>
</template>
