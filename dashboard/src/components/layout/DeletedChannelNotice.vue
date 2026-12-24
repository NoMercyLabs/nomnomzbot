<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// After a delete the channel is only hidden until the bot removes it for good. This row says until when and offers
// the way back. The bot lists a deleted channel to its owner only, so whoever sees the row may restore it.
import { computed } from 'vue';

import ActionRow from '@/components/layout/ActionRow.vue';
import { Button } from '@/components/ui/button';
import { useTime } from '@/composables/useTime';

const props = defineProps<{
  name?: string;
  permanentAfter: string;
  busy: boolean;
  primary?: boolean;
}>();

defineEmits<{ restore: [] }>();

const time = useTime();
const until = computed(() =>
  time.dateTime(props.permanentAfter));
</script>

<template>
  <ActionRow
    data-slot="deleted-channel"
    :title="name ?? $t('frame.channel.deleted.title')"
    :description="$t('frame.channel.deleted.help', { when: until })"
  >
    <Button
      data-restore
      :variant="primary ? 'default' : 'outline'"
      :disabled="busy"
      @click="$emit('restore')"
    >
      {{ $t('frame.channel.deleted.restore') }}
    </Button>
  </ActionRow>
</template>
