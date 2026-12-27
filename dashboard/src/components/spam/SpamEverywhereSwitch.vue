<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The moderator's own yes for every channel they moderate. It saves at once.
import { useQueryClient } from '@tanstack/vue-query';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { useOwnNameSpamEverywhere, useSetOwnNameSpamEverywhere } from '@/api/ownNameSpamEverywhere';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { FieldLabel } from '@/components/ui/field';
import { Skeleton } from '@/components/ui/skeleton';
import { Switch } from '@/components/ui/switch';
import { errorText } from '@/lib/errors';

// On a settings page the hint reads at the size of the rows beneath it; in the mod tools it stays small.
defineProps<{ page?: boolean }>();

const { t } = useI18n();
const queries = useQueryClient();
const choice = useOwnNameSpamEverywhere();
const save = useSetOwnNameSpamEverywhere();

// Every channel's "spam was not removed" notice can end with this yes, so those inboxes read again.
async function set(enabled: boolean): Promise<void> {
  try {
    await save.mutateAsync(enabled);

    await queries.invalidateQueries({
      predicate: (query) => query.queryKey[0] === 'channels' && query.queryKey[2] === 'action-required',
    });
  } catch (error) {
    toast.error(error instanceof Error
      ? errorText(error, t)
      : t('common.spamEverywhere.saveFailed'));
  }
}
</script>

<template>
  <div class="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-3 gap-y-1">
    <div class="min-w-0">
      <FieldLabel for="spam-everywhere">{{ $t('common.spamEverywhere.label') }}</FieldLabel>
      <p class="text-muted-foreground" :class="page ? 'text-sm' : 'text-xs'">
        {{ $t('common.spamEverywhere.hint') }}
      </p>
    </div>
    <!-- No switch before the choice is known: a switch that stands off would say "off". -->
    <Switch
      v-if="choice.data.value"
      id="spam-everywhere"
      data-spam-everywhere
      :model-value="choice.data.value.enabled"
      :disabled="save.isPending.value"
      @update:model-value="set"
    />
    <Skeleton v-else-if="choice.isPending.value" class="h-5 w-8 rounded-full" />
    <InlineNotice
      v-if="choice.isError.value"
      tone="error"
      compact
      class="col-span-2"
      @retry="choice.refetch()"
    >
      {{ $t('common.spamEverywhere.loadFailed') }}
    </InlineNotice>
  </div>
</template>
