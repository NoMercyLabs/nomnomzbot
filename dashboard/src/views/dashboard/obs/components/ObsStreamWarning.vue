<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The "added, but not on stream" warning for one overlay source. The install answer gives the first state; while a
// warning shows, the bot re-reads the source (on window focus and after Send to stream) so the warning stays for as
// long as the source is off stream. Send to stream runs the Studio Mode transition, and only when the person presses it.
import { computed, ref } from 'vue';

import {
  useObsOverlayStreamState,
  useObsSendToStream,
  type ObsSourceStreamState,
} from '@/api/obs';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { ensureWords } from '@/i18n';
import { obsWords } from '@/views/dashboard/obs/obsWords';
import { toastObsError } from '@/views/dashboard/obs/obsToast';

// The Overlays page shows this warning but never loaded the OBS words; the text would show raw keys without them.
// The translation lookup does not notify a render, so the words arriving flips this flag and the text redraws.
const wordsReady = ref<boolean>(false);

void ensureWords(obsWords).then(() => {
  wordsReady.value = true;
});

const props = defineProps<{
  sourceName: string;
  state: ObsSourceStreamState | null | undefined;
}>();

const { channelId } = useCurrentChannel();

const warned = computed<boolean>(() => props.state === 'PreviewOnly' || props.state === 'SceneNotLive');
const live = useObsOverlayStreamState(channelId, () => props.sourceName, warned);
const send = useObsSendToStream(channelId);

// A fresh answer beats the install answer; none yet means the install answer stands.
const current = computed<ObsSourceStreamState | null | undefined>(
  () => live.data.value ?? props.state,
);

function sendToStream(): void {
  send.mutate(props.sourceName, { onError: toastObsError });
}
</script>

<template>
  <InlineNotice
    v-if="current === 'PreviewOnly' || current === 'SceneNotLive'"
    :key="String(wordsReady)"
    :class="{ invisible: !wordsReady }"
    tone="warning"
    compact
    data-obs-stream-warning
    :data-obs-stream-state="current"
  >
    <span data-obs-stream-warning-text>
      {{ current === 'PreviewOnly'
        ? $t('dashboard.obs.streamWarning.previewOnly')
        : $t('dashboard.obs.streamWarning.sceneNotLive') }}
    </span>
    <Button
      v-if="current === 'PreviewOnly'"
      class="mt-2"
      size="sm"
      data-obs-send-to-stream
      :disabled="send.isPending.value"
      @click="sendToStream"
    >
      {{ send.isPending.value ? $t('dashboard.obs.streamWarning.sending') : $t('dashboard.obs.streamWarning.send') }}
    </Button>
  </InlineNotice>
</template>
