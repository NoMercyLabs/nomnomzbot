<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Twitch's suspicious-user flag for one person: the flag they have now, and only the changes that make sense
// from there. A person without a flag has nothing to clear. The buttons are outline: none is the primary
// action of the page.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useChannelAccess } from '@/api/access';
import {
  SUSPICIOUS_STATUSES,
  useSuspiciousChange,
  useSuspiciousFlag,
  type SuspiciousStatusKind,
} from '@/api/moderation';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { useUndoOffer } from '@/composables/useUndoOffer';

const props = defineProps<{ userId: string; name: string }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const access = useChannelAccess(channelId);
const change = useSuspiciousChange(channelId);

const canRead = computed<boolean>(() => access.can('moderation:suspicioususer:read'));
const canWrite = computed<boolean>(() => access.can('moderation:suspicioususer:write'));
const flag = useSuspiciousFlag(channelId, () =>
  canRead.value
    ? props.userId
    : null);
const state = usePanelState(flag);

const statusText = computed<string>(() =>
  flag.data.value
    ? t(`profile.suspicious.status.${flag.data.value}`)
    : t('profile.suspicious.none'));

const choices = computed<SuspiciousStatusKind[]>(() =>
  SUSPICIOUS_STATUSES.filter((status) => status !== flag.data.value));

const undoOffer = useUndoOffer(channelId);

const changedText = (status: SuspiciousStatusKind | null, name: string): string =>
  t(`profile.suspicious.changed.${status ?? 'none'}`, { name });

async function apply(status: SuspiciousStatusKind | null): Promise<void> {
  const { userId, name } = props;
  const before = flag.data.value ?? null;

  try {
    await change.mutateAsync({
      userId,
      name,
      status,
    });
  } catch {
    // The save itself put the refusal in the error inbox.
    return;
  }

  undoOffer.offer({
    about: `flag:${userId}`,
    message: changedText(status, name),
    undo: () => change.mutate({
      userId,
      name,
      status: before,
    }),
  });
}
</script>

<template>
  <section v-if="canRead" data-profile-suspicious class="grid gap-3">
    <h3 class="text-sm font-semibold">{{ $t("profile.suspicious.title") }}</h3>
    <p class="text-sm text-muted-foreground">{{ $t("profile.suspicious.explain") }}</p>
    <Skeleton v-if="state === 'loading'" class="h-15 rounded-lg" />
    <div v-else-if="state === 'error'" role="alert" class="flex items-center gap-3 text-sm">
      <span class="flex-1 text-destructive">{{ $t("profile.suspicious.error") }}</span>
      <Button type="button" variant="outline" size="sm" @click="flag.refetch()">
        {{ $t("common.panel.retry") }}
      </Button>
    </div>
    <p v-else data-suspicious-status class="text-sm font-medium">{{ statusText }}</p>
    <div v-if="canWrite && state === 'ready'" class="flex flex-wrap gap-2">
      <Button
        v-for="status in choices"
        :key="status"
        type="button"
        variant="outline"
        size="sm"
        :data-suspicious-set="status"
        :disabled="change.isPending.value"
        :loading="change.isPending.value && change.variables.value?.status === status"
        @click="apply(status)"
      >
        {{ $t(`profile.suspicious.set.${status}`) }}
      </Button>
      <Button
        v-if="flag.data.value"
        type="button"
        variant="outline"
        size="sm"
        data-suspicious-clear
        :disabled="change.isPending.value"
        :loading="change.isPending.value && change.variables.value?.status === null"
        @click="apply(null)"
      >
        {{ $t("profile.suspicious.clear") }}
      </Button>
    </div>
  </section>
</template>
