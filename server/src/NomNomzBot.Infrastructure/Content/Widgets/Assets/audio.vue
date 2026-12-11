<!--
  Audio
  The page where sound clips and redemption sounds play. The SDK plays them; the dot only shows that it is alive.

  Have fun making changes to this file and make it your own!

  Try this first: turn on the indicator in the settings. Then find .dot in the style part at the bottom
                  and change its width and height from 0.75rem to 2.5rem.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { onMounted, onUnmounted, ref } from 'vue';

const settings = NomNomz.defineSettings({
  showIndicator: field.toggle(false, {
    label: 'Show a speaking dot (setup only)',
    section: 'Content',
  }),
  accentColor: field.color('', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

const SHORT_FLASH_MS = 1500;

const speaking = ref(false);
let quietTimer: number | undefined;

function stop(): void {
  speaking.value = false;
}

function onSpeak(speech: NnzWidgetEventMap['tts_speak']): void {
  if (!settings.showIndicator) return;

  speaking.value = true;
  window.clearTimeout(quietTimer);
  quietTimer = window.setTimeout(stop, Number(speech.durationMs) || SHORT_FLASH_MS);
}

onMounted(() => {
  NomNomz.on('tts_speak', onSpeak);
});

onUnmounted(() => {
  NomNomz.off('tts_speak', onSpeak);
  window.clearTimeout(quietTimer);
});
</script>

<template>
  <div v-if="settings.showIndicator" class="nnz-page tts-audio" :class="{ speaking }">
    <span class="dot" />
  </div>
</template>

<style scoped>
.tts-audio {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 100%;
  height: 100%;
}

.dot {
  width: 0.75rem;
  height: 0.75rem;
  border-radius: 50%;
  background: var(--nnz-accent); /* the overlay host resolves the widget's, the channel's or the theme's color */
  opacity: 0.25;
  transition: opacity 120ms linear, transform 120ms linear;
}

.speaking .dot {
  opacity: 1;
  transform: scale(1.35);
}
</style>
