<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The message a reply answers, above the box that writes it, with the way out.
import Cross from '~icons/nnz/cross';
import EmailReply from '~icons/nnz/email-reply';

import type { ChatLine } from '@/api/chat';
import { Button } from '@/components/ui/button';

defineProps<{ line: ChatLine }>();
const emit = defineEmits<{ cancel: [] }>();
</script>

<template>
  <div
    data-reply-banner
    class="flex items-center gap-2 rounded-[calc(var(--radius-sm)+4px)] bg-muted py-1 ps-3 pe-1 text-sm"
  >
    <EmailReply class="size-4 flex-none text-muted-foreground" aria-hidden="true" />
    <p class="flex min-w-0 flex-1 gap-2">
      <span class="flex-none font-medium">{{ $t('dashboard.chat.reply.to', { name: line.displayName }) }}</span>
      <span class="truncate text-muted-foreground">{{ line.message }}</span>
    </p>
    <Button
      data-reply-cancel
      type="button"
      variant="ghost"
      size="icon"
      :aria-label="$t('dashboard.chat.reply.cancel')"
      @click="emit('cancel')"
    >
      <Cross class="size-5" aria-hidden="true" />
    </Button>
  </div>
</template>
