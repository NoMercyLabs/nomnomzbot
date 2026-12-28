<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { useChannelAccess } from '@/api/access';
import {
  openWindows,
  useEndLockdown,
  useExtendLockdown,
  useLockdown,
  useStartLockdown,
} from '@/api/lockdown';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import LoadingLine from '@/components/layout/LoadingLine.vue';
import { Button } from '@/components/ui/button';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';
import { formatTime } from '@/lib/time';

const props = defineProps<{ channelId: string | null }>();

const platform = 'twitch';
const { t, locale } = useI18n();
const access = useChannelAccess(() => props.channelId);
const canRead = computed(() => access.can('spam:lockdown:read'));
const canManage = computed(() => access.can('spam:lockdown:manage'));
const windows = useLockdown(() =>
  canRead.value
    ? props.channelId
    : null);
const state = usePanelState(windows);
const start = useStartLockdown(() => props.channelId);
const end = useEndLockdown(() => props.channelId);
const extend = useExtendLockdown(() => props.channelId);
const active = computed(() =>
  openWindows(windows.data.value).find((item) => item.platform === platform));
const until = computed(() =>
  active.value
    ? formatTime(active.value.expiresAt, 'time', locale.value)
    : '');

async function run(call: () => Promise<void>): Promise<void> {
  try {
    await call();
  } catch (error) {
    toast.error(error instanceof Error
      ? errorText(error, t)
      : t('dashboard.chat.modTools.failed'));
  }
}
</script>

<template>
  <section v-if="canRead" class="grid gap-2" data-lockdown>
    <h3 class="text-sm font-semibold">{{ $t('dashboard.chat.modTools.lockdown.title') }}</h3>
    <LoadingLine v-if="state === 'loading'">{{ $t('dashboard.chat.modTools.lockdown.loading') }}</LoadingLine>
    <InlineNotice
      v-else-if="state === 'error'"
      tone="error"
      :error="windows.error.value"
      compact
      @retry="windows.refetch()"
    >
      {{ $t('dashboard.chat.modTools.lockdown.loadFailed') }}
    </InlineNotice>
    <p
      v-else
      data-lockdown-state
      class="text-sm"
      :class="active
        ? 'font-semibold text-destructive'
        : 'text-muted-foreground'"
    >
      {{ active
        ? $t('dashboard.chat.modTools.lockdown.active', { time: until })
        : $t('dashboard.chat.modTools.lockdown.idle') }}
    </p>
    <div v-if="canManage && active" class="flex flex-wrap gap-2">
      <Button
        variant="outline"
        size="sm"
        data-lockdown-end
        :loading="end.isPending.value"
        @click="run(() => end.mutateAsync(platform))"
      >
        {{ $t('dashboard.chat.modTools.lockdown.end') }}
      </Button>
      <Button
        variant="ghost"
        size="sm"
        data-lockdown-extend
        :loading="extend.isPending.value"
        @click="run(() => extend.mutateAsync(platform))"
      >
        {{ $t('dashboard.chat.modTools.lockdown.extend') }}
      </Button>
    </div>
    <Button
      v-else-if="canManage"
      variant="destructive"
      size="sm"
      class="justify-self-start"
      data-lockdown-start
      :loading="start.isPending.value"
      @click="run(() => start.mutateAsync(platform))"
    >
      {{ $t('dashboard.chat.modTools.lockdown.start') }}
    </Button>
  </section>
</template>
