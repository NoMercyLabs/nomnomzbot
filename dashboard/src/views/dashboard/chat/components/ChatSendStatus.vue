<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Under a message this browser sent that did not go out: what happened and why, one Retry, and a dismiss.
// A message AutoMod holds is not refused, so it says so and offers no Retry.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import Cross from '~icons/nnz/cross';

import { useChannelAccess } from '@/api/access';
import type { ChatLine, ChatLineSending } from '@/api/chat';
import { Button } from '@/components/ui/button';

import { useOptimisticSend } from '../useOptimisticSend';

const props = defineProps<{
  line: ChatLine;
  sending: ChatLineSending['sending'];
}>();

const { t } = useI18n();
const access = useChannelAccess(() =>
  props.line.channelId);
const canSendAgain = computed<boolean>(() =>
  access.can(props.sending.feed === 'viewer'
    ? 'chat:viewer:send'
    : 'chat:send'));
const outbox = useOptimisticSend(() =>
  props.line.channelId, props.sending.feed);
const held = computed<boolean>(() =>
  props.sending.state === 'held');
const statusText = computed<string>(() => {
  if (held.value)
    return t('dashboard.chat.composer.pending.held');

  return props.sending.reason
    ? t('dashboard.chat.composer.pending.notSentBecause', { reason: props.sending.reason })
    : t('dashboard.chat.composer.pending.notSent');
});
</script>

<template>
  <div data-send-status :data-state="sending.state" role="status" class="flex flex-wrap items-center gap-x-2 text-xs/5 text-destructive/80">
    <span data-send-reason class="min-w-0 flex-1">{{ statusText }}</span>
    <template v-if="canSendAgain">
      <Button
        v-if="!held"
        data-send-retry
        variant="outline"
        size="sm"
        @click.stop="outbox.retry(line)"
      >
        {{ $t('dashboard.chat.composer.pending.retry') }}
      </Button>
      <Button
        data-send-dismiss
        variant="ghost"
        size="icon"
        :aria-label="$t('dashboard.chat.composer.pending.dismiss')"
        @click.stop="outbox.dismiss(line)"
      >
        <Cross class="size-5" aria-hidden="true" />
      </Button>
    </template>
  </div>
</template>
