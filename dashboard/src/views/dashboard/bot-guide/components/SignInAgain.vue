<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The streamer's own sign-in, renewed in place: for Twitch one button and the dialog every page uses for it, for
// Kick one button that opens the Kick window.
import { useQueryClient } from '@tanstack/vue-query';
import { ref, watch } from 'vue';

import { botStatusKey, connectionsKey } from '@/api/home';
import { twitchHealthKey } from '@/api/twitchHealth';
import TwitchRegrantDialog from '@/components/layout/TwitchRegrantDialog.vue';
import { Button } from '@/components/ui/button';
import { Spinner } from '@/components/ui/spinner';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useKickConnect } from '@/composables/useKickConnect';

import { useGuideChannel } from '../useGuideChannel';

withDefaults(defineProps<{ lead?: boolean }>(), { lead: false });

const emit = defineEmits<{ renewed: [] }>();

const queries = useQueryClient();
const { channelId } = useCurrentChannel();
const { platform } = useGuideChannel();
const kick = useKickConnect();
const open = ref(false);
const approved = ref(false);

// The answers are read again after the dialog closed: fresh ones may take this button away, and the dialog with it.
watch(open, (now) => {
  if (now || !approved.value) return;

  approved.value = false;
  void queries.invalidateQueries({ queryKey: connectionsKey(channelId.value) });
  void queries.invalidateQueries({ queryKey: botStatusKey(channelId.value) });
  void queries.invalidateQueries({ queryKey: twitchHealthKey(channelId.value ?? '') });
  emit('renewed');
});
</script>

<template>
  <Button
    v-if="platform === 'kick'"
    :variant="lead ? 'default' : 'outline'"
    data-action="guide-sign-in-again"
    :disabled="kick.pending.value"
    @click="kick.start('kick')"
  >
    <Spinner v-if="kick.pending.value" aria-hidden="true" />
    {{ $t('dashboard.botGuide.kick.signIn.action') }}
  </Button>
  <template v-else>
    <Button
      :variant="lead ? 'default' : 'outline'"
      data-action="guide-sign-in-again"
      @click="open = true"
    >
      {{ $t('dashboard.botGuide.signIn.action') }}
    </Button>
    <TwitchRegrantDialog v-model:open="open" connect="again" @approved="approved = true" />
  </template>
</template>
