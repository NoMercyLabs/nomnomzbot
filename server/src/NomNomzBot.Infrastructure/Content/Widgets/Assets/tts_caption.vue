<!--
  Speech caption
  Who speaks and what they say, while a spoken message plays. The SDK plays the sound on this same page.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .wave and change width from 4px to 12px.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { onMounted, onUnmounted, ref } from 'vue';

const settings = NomNomz.defineSettings({
  showText: field.toggle(true, { section: 'content' }),
  voiceLabel: field.toggle(false, { section: 'content' }),
  accentColor: field.color('', { section: 'appearance' }),
});
const shared = NomNomz.settings;

const SHORTEST_READ_MS = 3000;
const READ_MS_PER_LETTER = 55;

const active = ref(false);
const text = ref('');
const voice = ref('');
const user = ref('');
let hideTimer: number | undefined;

function hide(): void {
  active.value = false;
}

function readTime(): number {
  return Math.max(SHORTEST_READ_MS, text.value.length * READ_MS_PER_LETTER);
}

function onSpeak(speech: NnzWidgetEventMap['tts_speak']): void {
  text.value = speech.text || '';
  voice.value = speech.voice || '';
  user.value = speech.user || '';
  active.value = true;
  window.clearTimeout(hideTimer);
  hideTimer = window.setTimeout(hide, Number(speech.durationMs) || readTime());
}

onMounted(() => {
  NomNomz.on('tts_speak', onSpeak);
});

onUnmounted(() => {
  window.clearTimeout(hideTimer);
  NomNomz.off('tts_speak', onSpeak);
});
</script>

<template>
  <div v-if="active" class="nnz-widget nnz-pill nnz-enter nnz-placed nnz-ttscaption" :data-anchor="shared.anchor">
    <span class="indicator">
      <span class="wave w1" /><span class="wave w2" /><span class="wave w3" />
    </span>
    <span class="speaker">
      {{ user || 'TTS' }}<span v-if="settings.voiceLabel && voice" class="nnz-sub voice">({{ voice }})</span>
    </span>
    <span v-if="settings.showText && text" class="caption">{{ text }}</span>
  </div>
</template>

<style scoped>
.nnz-ttscaption {
  display: flex;
  max-width: 700px;
  pointer-events: none;
}
.indicator {
  display: inline-flex;
  align-items: flex-end;
  gap: 3px;
  height: 18px;
  flex: none;
}
.wave {
  width: 4px;
  border-radius: var(--nnz-radius-inner);
  background: var(--nnz-accent);
  animation: nnz-wave 0.9s ease-in-out infinite;
}
.w1 { height: 8px; }
.w2 { height: 16px; animation-delay: 0.15s; }
.w3 { height: 11px; animation-delay: 0.3s; }
@keyframes nnz-wave {
  0%, 100% { transform: scaleY(0.5); }
  50% { transform: scaleY(1); }
}
.speaker {
  flex: none;
  font-size: 14px;
  font-weight: 800;
}
.voice {
  margin-left: 4px;
  font-size: 12px;
}
.caption {
  min-width: 0;
  font-size: 16px;
  line-height: 1.4;
  word-break: break-word;
}
</style>
