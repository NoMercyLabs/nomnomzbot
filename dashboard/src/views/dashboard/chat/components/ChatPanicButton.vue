<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one destructive control of a chat header: an outline at rest, because the full red fill belongs to
// the alarm bar that this press brings up. The word shows from 448 px of header width; narrower, the icon
// carries the name for screen readers.
import ShieldAlert from '~icons/nnz/shield-alert';

import { Button } from '@/components/ui/button';

withDefaults(defineProps<{ panicking: boolean; size?: 'default' | 'sm' }>(), { size: 'default' });

defineEmits<{ panic: [] }>();
</script>

<template>
  <Button
    data-chat-panic
    variant="outline"
    :size="size"
    class="border-destructive text-destructive hover:bg-destructive/10 hover:text-destructive"
    :aria-label="$t('dashboard.chat.alarm.panic')"
    :disabled="panicking"
    @click="$emit('panic')"
  >
    <ShieldAlert class="size-4" aria-hidden="true" />
    <span class="sr-only @md:not-sr-only">{{ $t('dashboard.chat.alarm.panic') }}</span>
  </Button>
</template>
