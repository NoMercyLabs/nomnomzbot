<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A held or flagged item in the chat feed: who, what, why, and Allow or Deny while it is open. A warning rail
// marks it apart from chat; once anyone resolves it, the line says the verdict and who gave it.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type { ReviewQueueItem } from '@/api/home';
import InlineFlow from '@/components/layout/InlineFlow.vue';
import UserName from '@/components/layout/UserName.vue';
import { Button } from '@/components/ui/button';
import { useTime } from '@/composables/useTime';

import { spacingPadding, type ChatDisplay } from '../chatDisplay';

const props = defineProps<{
  item: ReviewQueueItem;
  display: ChatDisplay;
  canResolve: boolean;
  compact?: boolean;
}>();

defineEmits<{
  allow: [id: string];
  deny: [id: string];
  undoDeny: [id: string];
}>();

const { t, te } = useI18n();
const clock = useTime();

const open = computed(() =>
  props.item.status === 'pending');

const name = computed(() =>
  props.item.targetUsernameSnapshot ?? '');

const reason = computed<string>(() => {
  const key = `dashboard.chat.attention.reason.${props.item.source}`;

  return te(key)
    ? t(key, { category: props.item.autoModCategory ?? '' })
    : t('dashboard.chat.attention.reason.other');
});

const verdict = computed<string>(() => {
  const key = `dashboard.chat.attention.status.${props.item.status}`;
  const by = props.item.resolvedByName ?? t('dashboard.chat.attention.someone');

  return te(key)
    ? t(key, { name: by })
    : props.item.status;
});

const stamp = computed<string>(() =>
  props.display.timestamps === '12'
    ? clock.time12(props.item.createdAt)
    : clock.time24(props.item.createdAt));
</script>

<template>
  <div
    :data-line-id="`attention:${item.id}`"
    data-attention
    :data-status="item.status"
    class="flex gap-2 border-s-2 text-sm/6"
    :class="[
      spacingPadding[display.spacing],
      compact ? 'px-2' : 'px-3',
      open ? 'border-warning bg-warning/10' : 'border-border',
    ]"
  >
    <time
      v-if="display.timestamps !== 'off'"
      class="flex-none text-muted-foreground tabular-nums"
      :datetime="item.createdAt"
    >{{ stamp }}</time>
    <div class="grid min-w-0 flex-1 gap-1">
      <p class="text-xs font-medium text-muted-foreground">
        <span class="sr-only">{{ $t('dashboard.chat.attention.label') }}</span>
        <span data-attention-reason>{{ reason }}</span>
      </p>
      <p class="wrap-anywhere" :class="{ 'text-muted-foreground': !open }">
        <UserName
          v-if="item.targetTwitchUserId"
          :user-id="item.targetTwitchUserId"
          :name="name"
          class="font-semibold"
        />
        <strong v-else class="font-semibold">{{ name }}</strong>
        <span v-if="item.messageContentSnapshot" data-attention-text class="block">{{
          item.messageContentSnapshot
        }}</span>
      </p>
      <div v-if="open && canResolve" data-attention-actions class="flex flex-nowrap items-center gap-2">
        <Button data-attention-allow variant="outline" size="sm" @click="$emit('allow', item.id)">
          {{ $t('dashboard.chat.attention.allow') }}
        </Button>
        <InlineFlow
          kind="apply"
          :label="$t('dashboard.chat.attention.review', { name })"
          :result="$t('dashboard.chat.attention.denied')"
          :action="() => $emit('deny', item.id)"
          :revert="() => $emit('undoDeny', item.id)"
        >
          <Button data-attention-deny variant="destructive" size="sm">
            {{ $t('dashboard.chat.attention.deny') }}
          </Button>
        </InlineFlow>
      </div>
      <p v-else-if="!open" data-attention-verdict class="text-xs text-muted-foreground">
        {{ verdict }}
      </p>
    </div>
  </div>
</template>
