<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A held or flagged item in the chat feed: who, what, why, and Allow or Deny while it is open. While it
// is open the line is as loud as the loudest event, so a held message is never lost among them; once anyone resolves it, the line says the verdict and who gave it.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { humanize } from '@/lib/text';
import AlertTriangle from '~icons/nnz/alert-triangle';

import { reviewReasonSource, type ReviewQueueItem } from '@/api/home';
import InlineFlow from '@/components/layout/InlineFlow.vue';
import UserName from '@/components/layout/UserName.vue';
import { Button } from '@/components/ui/button';

import type { ChatDisplay } from '../chatDisplay';
import type { LineTone } from '../lineTone';
import ChatLineFrame from './ChatLineFrame.vue';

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

const open = computed(() =>
  props.item.status === 'pending');

const tone = computed<LineTone>(() =>
  open.value
    ? 'warning'
    : 'neutral');

const name = computed(() =>
  props.item.targetUsernameSnapshot ?? '');

const reason = computed<string>(() => {
  const key = `dashboard.chat.attention.reason.${reviewReasonSource(props.item)}`;

  return te(key)
    ? t(key, { category: props.item.autoModCategory ?? '' })
    : t('dashboard.chat.attention.reason.other');
});

const verdict = computed<string>(() => {
  const key = `dashboard.chat.attention.status.${props.item.status}`;
  const by = props.item.resolvedByName ?? t('dashboard.chat.attention.someone');

  return te(key)
    ? t(key, { name: by })
    : humanize(props.item.status);
});
</script>

<template>
  <ChatLineFrame
    :data-line-id="`attention:${item.id}`"
    data-attention
    :data-status="item.status"
    :display="display"
    :timestamp="item.createdAt"
    :tone="tone"
    :level="open ? 'loud' : undefined"
    :compact="compact"
  >
    <template #icon>
      <AlertTriangle class="size-4" />
    </template>
    <template #label>
      <span class="sr-only">{{ $t('dashboard.chat.attention.label') }}</span>
      <span data-attention-reason>{{ reason }}</span>
    </template>
    <p class="wrap-anywhere" :class="{ 'text-muted-foreground': !open }">
      <UserName
        v-if="item.targetTwitchUserId"
        :user-id="item.targetTwitchUserId"
        :name="name"
      />
      <strong v-else class="font-medium">{{ name }}</strong>
      <span v-if="item.messageContentSnapshot" data-attention-text class="block">{{
        item.messageContentSnapshot
      }}</span>
    </p>
    <div v-if="open && canResolve" data-attention-actions class="mt-1 flex flex-nowrap items-center gap-2">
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
  </ChatLineFrame>
</template>
