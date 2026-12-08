<!-- SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0  (c) NoMercy Labs -->
<!-- The page where sound clips and redemption sounds play. The SDK plays them; the dot only shows that it is alive. -->
<script setup lang="ts">
import { onMounted, onUnmounted, ref } from 'vue';

const settings = NomNomz.defineSettings({
  showIndicator: field.toggle(false, { section: 'content' }),
  accentColor: field.color('', { section: 'appearance' }),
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
  <div v-if="settings.showIndicator" class="tts-audio" :class="{ speaking }">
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
  width: 12px;
  height: 12px;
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
